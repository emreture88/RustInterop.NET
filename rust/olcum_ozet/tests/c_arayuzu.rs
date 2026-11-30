//! C arayüzünü, .NET'in kullanacağı gibi ham işaretçilerle çağıran testler.

use std::ffi::{CStr, c_char};
use std::ptr;

use olcum_ozet::OlcumOzeti;
use olcum_ozet::ffi::*;
use olcum_ozet::hata::*;

/// Son hata mesajını alır, kopyalar ve Rust'a geri verir; .NET'teki akışın aynısı.
fn son_hata() -> Option<String> {
    let ham = olcum_son_hata_mesaji();
    if ham.is_null() {
        return None;
    }
    let metin = unsafe { CStr::from_ptr(ham) }.to_str().unwrap().to_owned();
    unsafe { olcum_metin_serbest_birak(ham) };
    Some(metin)
}

#[test]
fn ozet_hesapla_basarili() {
    let veri = [1.0, 2.0, 3.0, 4.0];
    let mut sonuc = OlcumOzeti::default();
    let kod = unsafe { olcum_ozet_hesapla(veri.as_ptr(), veri.len(), &mut sonuc) };
    assert_eq!(kod, OLCUM_BASARILI);
    assert_eq!(sonuc.adet, 4);
    assert_eq!(sonuc.ortalama, 2.5);
    assert_eq!(son_hata(), None, "başarılı çağrı eski hatayı temizlemeli");
}

#[test]
fn bos_isaretci_ve_bos_dizi() {
    let mut sonuc = OlcumOzeti::default();
    // .NET'te boş Span sabitlenince (null, 0) gelir: bu bir argüman hatası değil, boş girdidir.
    assert_eq!(unsafe { olcum_ozet_hesapla(ptr::null(), 0, &mut sonuc) }, OLCUM_BOS_GIRDI);
    assert_eq!(unsafe { olcum_ozet_hesapla(ptr::null(), 3, &mut sonuc) }, OLCUM_GECERSIZ_ARGUMAN);
    let veri = [1.0];
    assert_eq!(
        unsafe { olcum_ozet_hesapla(veri.as_ptr(), 1, ptr::null_mut()) },
        OLCUM_GECERSIZ_ARGUMAN
    );
    assert!(son_hata().unwrap().contains("sonuc"));
}

#[test]
fn nan_hata_kodu_ve_mesaji() {
    let veri = [1.0, 2.0, f64::NAN];
    let mut sonuc = OlcumOzeti::default();
    let kod = unsafe { olcum_ozet_hesapla(veri.as_ptr(), veri.len(), &mut sonuc) };
    assert_eq!(kod, OLCUM_GECERSIZ_DEGER);
    assert!(son_hata().unwrap().contains("2. indeks"));
}

#[test]
fn panik_sinirda_yakalanir_ve_sonraki_cagrilar_calisir() {
    assert_eq!(olcum_panik_denemesi(), OLCUM_PANIK);
    assert!(son_hata().unwrap().contains("panik"));

    let veri = [5.0];
    let mut sonuc = OlcumOzeti::default();
    assert_eq!(unsafe { olcum_ozet_hesapla(veri.as_ptr(), 1, &mut sonuc) }, OLCUM_BASARILI);
}

#[test]
fn csv_tam_yasam_dongusu() {
    let metin = "zaman_ms;sıcaklık\n1;20,5\n2;21,5\n".as_bytes();
    let mut tablo = ptr::null_mut();
    let kod = unsafe { olcum_csv_ayristir(metin.as_ptr(), metin.len(), b';', &mut tablo) };
    assert_eq!(kod, OLCUM_BASARILI);
    assert!(!tablo.is_null());

    let mut sayi = 0usize;
    assert_eq!(unsafe { olcum_csv_sutun_sayisi(tablo, &mut sayi) }, OLCUM_BASARILI);
    assert_eq!(sayi, 2);

    let mut ad: *mut c_char = ptr::null_mut();
    assert_eq!(unsafe { olcum_csv_sutun_adi(tablo, 1, &mut ad) }, OLCUM_BASARILI);
    assert_eq!(unsafe { CStr::from_ptr(ad) }.to_str().unwrap(), "sıcaklık");
    unsafe { olcum_metin_serbest_birak(ad) };

    let mut ozet = OlcumOzeti::default();
    assert_eq!(unsafe { olcum_csv_sutun_ozeti(tablo, 1, &mut ozet) }, OLCUM_BASARILI);
    assert_eq!(ozet.ortalama, 21.0);

    assert_eq!(unsafe { olcum_csv_sutun_ozeti(tablo, 7, &mut ozet) }, OLCUM_SUTUN_BULUNAMADI);

    unsafe { olcum_csv_serbest_birak(tablo) };
    unsafe { olcum_csv_serbest_birak(ptr::null_mut()) }; // boş işaretçi güvenli
}

#[test]
fn gecersiz_utf8_reddedilir_ve_cikti_bos_kalir() {
    let metin = [b'a', b'\n', 0xFF, 0xFE];
    let mut tablo = 0x1 as *mut _; // çöp değer: fonksiyon bunu boşa çekmeli
    let kod = unsafe { olcum_csv_ayristir(metin.as_ptr(), metin.len(), b',', &mut tablo) };
    assert_eq!(kod, OLCUM_GECERSIZ_UTF8);
    assert!(tablo.is_null());
    assert!(son_hata().unwrap().contains("2. bayt"));
}

#[test]
fn surum_statik_metin() {
    let surum = unsafe { CStr::from_ptr(olcum_surum()) }.to_str().unwrap();
    assert_eq!(surum, env!("CARGO_PKG_VERSION"));
}

#[test]
fn hata_mesaji_is_parcacigina_ozel() {
    let veri = [f64::INFINITY];
    let mut sonuc = OlcumOzeti::default();
    unsafe { olcum_ozet_hesapla(veri.as_ptr(), 1, &mut sonuc) };

    // Başka bir iş parçacığı bu hatayı görmemeli.
    let diger = std::thread::spawn(son_hata).join().unwrap();
    assert_eq!(diger, None);
    assert!(son_hata().is_some());
}

#[test]
fn ozet_yapisinin_boyutu_ve_hizalamasi() {
    // .NET tarafındaki yapı 72 bayt ve 8 bayt hizalı olmalı (1 u64 + 8 f64).
    assert_eq!(std::mem::size_of::<OlcumOzeti>(), 72);
    assert_eq!(std::mem::align_of::<OlcumOzeti>(), 8);
}
