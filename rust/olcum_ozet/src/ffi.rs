//! C arayüzü: .NET'in (veya C, Python, Go...) çağırdığı fonksiyonlar.
//!
//! Projedeki bütün `unsafe` kod bu dosyadadır. Buradaki her fonksiyon aynı
//! kalıbı izler:
//!
//! 1. Gövde `sinirda_calistir` içinde çalışır; panik C sınırını asla geçmez.
//! 2. Gelen işaretçiler boş (null) mu diye kontrol edilir.
//! 3. Ham işaretçiler Rust dilimlerine (`&[f64]`, `&str`) çevrilir.
//! 4. Saf Rust katmanı çağrılır.
//! 5. Sonuç çağıranın verdiği çıktı işaretçisine yazılır, `i32` hata kodu döner.
//!
//! ## Bellek sahipliği kuralları
//!
//! * Çağıranın verdiği diziler (ölçümler, CSV baytları) **ödünç alınır**.
//!   Rust bunları yalnızca çağrı süresince okur, saklamaz ve serbest bırakmaz.
//! * Rust'ın ayırdığı her şey (CSV tablosu, hata mesajı, sütun adı) **yine
//!   Rust'a geri verilerek** serbest bırakılır: `olcum_csv_serbest_birak`,
//!   `olcum_metin_serbest_birak`. .NET'in `Marshal.FreeHGlobal` ile, C'nin
//!   `free` ile bu belleği bırakması tanımsız davranıştır; ayırıcılar farklıdır.
//! * `olcum_surum` statik bir metin döndürür ve **serbest bırakılmamalıdır**.

use std::cell::RefCell;
use std::ffi::{CString, c_char};
use std::panic::{AssertUnwindSafe, catch_unwind};
use std::ptr;

use crate::csv::{CsvTablosu, csv_ayristir};
use crate::hata::*;
use crate::ozet::{OlcumOzeti, ozetle};

// ---------------------------------------------------------------------------
// Son hata mesajı
// ---------------------------------------------------------------------------

thread_local! {
    /// Her iş parçacığının kendi son hata mesajı vardır. Böylece iki .NET
    /// iş parçacığı aynı anda hata alırsa mesajlar birbirine karışmaz.
    /// (C'deki `errno` ve Windows'taki `GetLastError` ile aynı fikir.)
    static SON_HATA: RefCell<Option<String>> = const { RefCell::new(None) };
}

fn son_hatayi_yaz(mesaj: String) {
    SON_HATA.with(|hucre| *hucre.borrow_mut() = Some(mesaj));
}

fn son_hatayi_temizle() {
    SON_HATA.with(|hucre| *hucre.borrow_mut() = None);
}

/// Rust metnini C'nin anlayacağı, sonu NUL baytıyla biten bir metne çevirip
/// sahipliği çağırana devreder. Çağıran `olcum_metin_serbest_birak` ile geri vermelidir.
fn c_metnine_devret(metin: &str) -> *mut c_char {
    // Metnin ortasında NUL baytı varsa C metni olarak ifade edilemez; o noktada keseriz.
    let nul_oncesi = metin.split('\0').next().unwrap_or("");
    match CString::new(nul_oncesi) {
        Ok(c_metin) => c_metin.into_raw(),
        Err(_) => ptr::null_mut(), // split sonrası olamaz, yine de güvenli dal
    }
}

// ---------------------------------------------------------------------------
// Panik sınırı
// ---------------------------------------------------------------------------

/// Verilen işi çalıştırır ve sonucu C hata koduna çevirir.
///
/// Rust 1.81'den beri `extern "C"` bir fonksiyondan dışarı taşan panik süreci
/// doğrudan sonlandırır (abort). Yani .NET uygulamanız hiçbir istisna görmeden,
/// `finally` blokları çalışmadan kapanır. `catch_unwind` paniği burada yakalar
/// ve onu sıradan bir hata koduna çevirir.
///
/// `AssertUnwindSafe`: kapanış (closure) içindeki `&mut` referanslar nedeniyle
/// derleyici "panik ortasında yarım kalmış durum gözlemlenebilir" diye uyarır.
/// Panikten sonra o veriyi kullanmadığımız (yalnızca kod döndürdüğümüz) için
/// bu güvencenin sorumluluğunu biz alıyoruz.
fn sinirda_calistir<F>(is: F) -> i32
where
    F: FnOnce() -> Result<(), OzetHatasi>,
{
    match catch_unwind(AssertUnwindSafe(is)) {
        Ok(Ok(())) => {
            son_hatayi_temizle();
            OLCUM_BASARILI
        }
        Ok(Err(hata)) => {
            son_hatayi_yaz(hata.to_string());
            hata.kod()
        }
        Err(panik_yuku) => {
            let ayrinti = if let Some(metin) = panik_yuku.downcast_ref::<&str>() {
                (*metin).to_owned()
            } else if let Some(metin) = panik_yuku.downcast_ref::<String>() {
                metin.clone()
            } else {
                "ayrıntı yok".to_owned()
            };
            son_hatayi_yaz(format!("Rust tarafında beklenmeyen panik: {ayrinti}"));
            OLCUM_PANIK
        }
    }
}

/// Boş işaretçi kontrolü yapıp çıktı işaretçisine güvenle yazar.
///
/// # Safety
/// `cikti` boş değilse, `T` için yazılabilir ve hizalı bir alanı göstermelidir.
unsafe fn ciktiya_yaz<T>(cikti: *mut T, deger: T) {
    // SAFETY: çağıran, `cikti`nın geçerli olduğunu garanti eder; boşluğu
    // çağıran fonksiyonlar en başta kontrol ediyor.
    unsafe { cikti.write(deger) };
}

/// Ham işaretçi + uzunluğu ödünç alınmış bir dilime çevirir.
///
/// # Safety
/// `veri` boş değilse `uzunluk` adet `T` için okunabilir ve hizalı olmalı,
/// dilim yaşadığı sürece başka bir yerden değiştirilmemelidir.
unsafe fn dilime_cevir<'a, T>(veri: *const T, uzunluk: usize) -> Result<&'a [T], OzetHatasi> {
    if uzunluk == 0 {
        // .NET'te boş bir Span'i `fixed` ile sabitlemek boş işaretçi verir.
        // `from_raw_parts` boş işaretçiyi kabul etmediği için ayrı ele alıyoruz.
        return Ok(&[]);
    }
    if veri.is_null() {
        return Err(OzetHatasi::GecersizArguman("veri boş işaretçi ama uzunluk sıfırdan büyük"));
    }
    // SAFETY: yukarıdaki kontroller ve fonksiyonun sözleşmesi.
    Ok(unsafe { std::slice::from_raw_parts(veri, uzunluk) })
}

// ---------------------------------------------------------------------------
// Dizi özeti
// ---------------------------------------------------------------------------

/// `uzunluk` adet f64'ün özetini `sonuc`a yazar.
///
/// Dizi kopyalanmaz; .NET tarafı Span'i sabitleyip (pin) doğrudan adresini verir.
///
/// # Safety
/// `veri`, `uzunluk` adet f64 için okunabilir olmalı; `sonuc` yazılabilir bir
/// `OlcumOzeti` alanını göstermelidir.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn olcum_ozet_hesapla(
    veri: *const f64,
    uzunluk: usize,
    sonuc: *mut OlcumOzeti,
) -> i32 {
    sinirda_calistir(|| {
        if sonuc.is_null() {
            return Err(OzetHatasi::GecersizArguman("sonuc boş işaretçi"));
        }
        let dilim = unsafe { dilime_cevir(veri, uzunluk)? };
        let ozet = ozetle(dilim)?;
        unsafe { ciktiya_yaz(sonuc, ozet) };
        Ok(())
    })
}

// ---------------------------------------------------------------------------
// CSV tablosu (opak tutamaç)
// ---------------------------------------------------------------------------

/// UTF-8 CSV metnini ayrıştırır ve tabloyu opak bir tutamaç olarak verir.
///
/// Başarıda `*tablo_cikti` Rust'ın ayırdığı tabloyu gösterir; sahibi artık
/// çağırandır ve işi bitince `olcum_csv_serbest_birak` çağırmalıdır.
/// Hata durumunda `*tablo_cikti` boş işaretçi olur, serbest bırakılacak bir şey yoktur.
///
/// # Safety
/// `metin`, `uzunluk` bayt için okunabilir olmalı; `tablo_cikti` yazılabilir
/// bir işaretçi alanını göstermelidir.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn olcum_csv_ayristir(
    metin: *const u8,
    uzunluk: usize,
    ayirici: u8,
    tablo_cikti: *mut *mut CsvTablosu,
) -> i32 {
    if tablo_cikti.is_null() {
        son_hatayi_yaz("Geçersiz argüman: tablo_cikti boş işaretçi".to_owned());
        return OLCUM_GECERSIZ_ARGUMAN;
    }
    // Ne olursa olsun önce boş yazıyoruz: hata dalında çağıran çöp bir adresi
    // serbest bırakmaya kalkmasın.
    unsafe { ciktiya_yaz(tablo_cikti, ptr::null_mut()) };

    sinirda_calistir(|| {
        let baytlar = unsafe { dilime_cevir(metin, uzunluk)? };
        // UTF-8 doğrulaması burada, sınırda yapılır. İçeride artık &str ile
        // çalıştığımız için hiçbir yerde geçersiz metin olasılığını düşünmeyiz.
        let metin = std::str::from_utf8(baytlar)
            .map_err(|hata| OzetHatasi::GecersizUtf8 { bayt_konumu: hata.valid_up_to() })?;
        let tablo = csv_ayristir(metin, ayirici)?;
        // Box::into_raw: tablonun sahipliğini Rust'tan alıp ham işaretçiye
        // dönüştürür. Rust artık bu belleği kendiliğinden bırakmaz.
        unsafe { ciktiya_yaz(tablo_cikti, Box::into_raw(Box::new(tablo))) };
        Ok(())
    })
}

/// # Safety
/// `tablo`, `olcum_csv_ayristir`'dan alınmış ve henüz serbest bırakılmamış olmalıdır.
unsafe fn tabloyu_odunc_al<'a>(tablo: *const CsvTablosu) -> Result<&'a CsvTablosu, OzetHatasi> {
    // SAFETY: sözleşme gereği tablo ya boştur ya da canlı bir Box'tan gelir.
    unsafe { tablo.as_ref() }.ok_or(OzetHatasi::GecersizArguman("tablo boş işaretçi"))
}

/// # Safety
/// `tablo` geçerli bir tutamaç, `sayi` yazılabilir bir `usize` alanı olmalıdır.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn olcum_csv_sutun_sayisi(tablo: *const CsvTablosu, sayi: *mut usize) -> i32 {
    sinirda_calistir(|| {
        if sayi.is_null() {
            return Err(OzetHatasi::GecersizArguman("sayi boş işaretçi"));
        }
        let tablo = unsafe { tabloyu_odunc_al(tablo)? };
        unsafe { ciktiya_yaz(sayi, tablo.sutun_sayisi()) };
        Ok(())
    })
}

/// Sütun adını yeni ayrılmış, NUL ile biten bir UTF-8 metin olarak verir.
/// Çağıran metni `olcum_metin_serbest_birak` ile geri vermelidir.
///
/// # Safety
/// `tablo` geçerli bir tutamaç, `ad_cikti` yazılabilir bir işaretçi alanı olmalıdır.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn olcum_csv_sutun_adi(
    tablo: *const CsvTablosu,
    indeks: usize,
    ad_cikti: *mut *mut c_char,
) -> i32 {
    sinirda_calistir(|| {
        if ad_cikti.is_null() {
            return Err(OzetHatasi::GecersizArguman("ad_cikti boş işaretçi"));
        }
        unsafe { ciktiya_yaz(ad_cikti, ptr::null_mut()) };
        let tablo = unsafe { tabloyu_odunc_al(tablo)? };
        let ad = tablo.sutun_adi(indeks)?;
        unsafe { ciktiya_yaz(ad_cikti, c_metnine_devret(ad)) };
        Ok(())
    })
}

/// # Safety
/// `tablo` geçerli bir tutamaç, `sonuc` yazılabilir bir `OlcumOzeti` alanı olmalıdır.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn olcum_csv_sutun_ozeti(
    tablo: *const CsvTablosu,
    indeks: usize,
    sonuc: *mut OlcumOzeti,
) -> i32 {
    sinirda_calistir(|| {
        if sonuc.is_null() {
            return Err(OzetHatasi::GecersizArguman("sonuc boş işaretçi"));
        }
        let tablo = unsafe { tabloyu_odunc_al(tablo)? };
        let ozet = tablo.sutun_ozeti(indeks)?;
        unsafe { ciktiya_yaz(sonuc, ozet) };
        Ok(())
    })
}

/// Tabloyu serbest bırakır. Boş işaretçi verilirse hiçbir şey yapmaz.
///
/// # Safety
/// `tablo` ya boş olmalı ya da `olcum_csv_ayristir`'dan alınmış ve daha önce
/// serbest bırakılmamış olmalıdır. Aynı tutamacı iki kez vermek (double free)
/// tanımsız davranıştır; .NET tarafında SafeHandle bunu engeller.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn olcum_csv_serbest_birak(tablo: *mut CsvTablosu) {
    if tablo.is_null() {
        return;
    }
    // Box::from_raw sahipliği geri alır; Box kapsam dışına çıkınca tablo ve
    // içindeki bütün Vec'ler Rust'ın kendi ayırıcısıyla serbest bırakılır.
    // Vec/String'in drop'u panik üretmez, bu yüzden burada catch_unwind gerekmez.
    drop(unsafe { Box::from_raw(tablo) });
}

// ---------------------------------------------------------------------------
// Metinler
// ---------------------------------------------------------------------------

/// Bu iş parçacığında son başarısız çağrının açıklaması. Hata yoksa boş işaretçi.
/// Dönen metin `olcum_metin_serbest_birak` ile geri verilmelidir.
#[unsafe(no_mangle)]
pub extern "C" fn olcum_son_hata_mesaji() -> *mut c_char {
    SON_HATA.with(|hucre| match hucre.borrow().as_deref() {
        Some(mesaj) => c_metnine_devret(mesaj),
        None => ptr::null_mut(),
    })
}

/// Rust'ın verdiği bir metni geri alır ve serbest bırakır. Boş işaretçi güvenlidir.
///
/// # Safety
/// `metin` bu kütüphanenin döndürdüğü ve daha önce serbest bırakılmamış bir
/// metin olmalıdır (`olcum_surum` hariç; o statiktir).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn olcum_metin_serbest_birak(metin: *mut c_char) {
    if !metin.is_null() {
        // CString::from_raw, into_raw ile verilen belleği geri alır.
        drop(unsafe { CString::from_raw(metin) });
    }
}

/// Kütüphane sürümü. Statik bellekte durur: **serbest bırakmayın**.
#[unsafe(no_mangle)]
pub extern "C" fn olcum_surum() -> *const c_char {
    // concat! derleme anında sonuna NUL ekliyor; ömrü programın ömrü kadar.
    concat!(env!("CARGO_PKG_VERSION"), "\0").as_ptr().cast()
}

/// Yalnızca gösterim ve test amaçlı: bilerek panik üretir. Panik sınırda
/// yakalanır ve `OLCUM_PANIK` döner; süreç ayakta kalır.
#[unsafe(no_mangle)]
pub extern "C" fn olcum_panik_denemesi() -> i32 {
    sinirda_calistir(|| {
        let bos: Vec<f64> = Vec::new();
        // Sınır dışı indeksleme: gerçek hayatta en sık görülen panik nedeni.
        let _ = bos[3];
        Ok(())
    })
}
