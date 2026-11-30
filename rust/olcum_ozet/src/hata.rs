//! Hata tipleri ve C arayüzünde kullanılan sayısal hata kodları.
//!
//! C sınırından Rust'ın `Result` tipi geçemez. Bu yüzden her fonksiyon bir
//! `i32` döndürür: 0 başarı, diğer değerler aşağıdaki sabitlerden biri.
//! Hatanın insan tarafından okunacak açıklaması ise ayrıca
//! `olcum_son_hata_mesaji` ile alınır (bkz. `ffi` modülü).
//!
//! Buradaki sayılar .NET tarafındaki `OlcumHataKodu` enum'ı ile birebir
//! aynı olmak zorundadır. Birini değiştirirseniz diğerini de değiştirin.

use std::fmt;

pub const OLCUM_BASARILI: i32 = 0;
pub const OLCUM_GECERSIZ_ARGUMAN: i32 = 1;
pub const OLCUM_BOS_GIRDI: i32 = 2;
pub const OLCUM_GECERSIZ_DEGER: i32 = 3;
pub const OLCUM_GECERSIZ_UTF8: i32 = 4;
pub const OLCUM_CSV_BICIM_HATASI: i32 = 5;
pub const OLCUM_SUTUN_BULUNAMADI: i32 = 6;
/// Rust tarafında beklenmeyen bir panik oluştu ve sınırda yakalandı.
pub const OLCUM_PANIK: i32 = 99;

/// Kütüphanenin üretebileceği bütün hatalar.
#[derive(Debug, Clone, PartialEq)]
pub enum OzetHatasi {
    /// Boş işaretçi gibi, çağıranın programlama hatasından kaynaklanan durumlar.
    GecersizArguman(&'static str),
    /// Özetlenecek hiç değer yok.
    BosGirdi,
    /// Dizide NaN veya sonsuz değer var. Bu değerler ortalamayı ve sıralamayı
    /// anlamsız hale getirdiği için sessizce atlamak yerine reddediyoruz.
    GecersizDeger { indeks: usize },
    /// Gelen bayt dizisi geçerli UTF-8 değil.
    GecersizUtf8 { bayt_konumu: usize },
    /// CSV metni beklenen biçimde değil. `satir` 1'den başlar.
    CsvBicim { satir: usize, aciklama: String },
    /// İstenen sütun indeksi tabloda yok.
    SutunBulunamadi { indeks: usize, sutun_sayisi: usize },
}

impl OzetHatasi {
    /// C arayüzünde döndürülecek sayısal kod.
    pub fn kod(&self) -> i32 {
        match self {
            OzetHatasi::GecersizArguman(_) => OLCUM_GECERSIZ_ARGUMAN,
            OzetHatasi::BosGirdi => OLCUM_BOS_GIRDI,
            OzetHatasi::GecersizDeger { .. } => OLCUM_GECERSIZ_DEGER,
            OzetHatasi::GecersizUtf8 { .. } => OLCUM_GECERSIZ_UTF8,
            OzetHatasi::CsvBicim { .. } => OLCUM_CSV_BICIM_HATASI,
            OzetHatasi::SutunBulunamadi { .. } => OLCUM_SUTUN_BULUNAMADI,
        }
    }
}

impl fmt::Display for OzetHatasi {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            OzetHatasi::GecersizArguman(aciklama) => write!(f, "Geçersiz argüman: {aciklama}"),
            OzetHatasi::BosGirdi => write!(f, "Özetlenecek değer yok."),
            OzetHatasi::GecersizDeger { indeks } => {
                write!(f, "{indeks}. indeksteki değer NaN veya sonsuz.")
            }
            OzetHatasi::GecersizUtf8 { bayt_konumu } => {
                write!(f, "Metin geçerli UTF-8 değil ({bayt_konumu}. bayttan itibaren).")
            }
            OzetHatasi::CsvBicim { satir, aciklama } => {
                write!(f, "CSV {satir}. satır: {aciklama}")
            }
            OzetHatasi::SutunBulunamadi { indeks, sutun_sayisi } => write!(
                f,
                "{indeks} numaralı sütun yok; tabloda {sutun_sayisi} sütun var."
            ),
        }
    }
}

impl std::error::Error for OzetHatasi {}
