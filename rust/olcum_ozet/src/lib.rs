//! # olcum_ozet
//!
//! Büyük ölçüm dizilerinin (f64) özetini çıkaran küçük bir kütüphane:
//! adet, ortalama, en küçük, en büyük, örneklem standart sapması ve
//! yüzdelikler (p50, p90, p95, p99). Ayrıca başlık satırı olan basit bir
//! CSV metnini sütunlara ayırıp her sütunu ayrı ayrı özetleyebilir.
//!
//! Kütüphane iki katmandan oluşur:
//!
//! * Saf Rust katmanı ([`ozet`], [`csv`], [`hata`]): hiç `unsafe` içermez,
//!   normal Rust tipleriyle (`&[f64]`, `&str`, `Result`) çalışır ve
//!   `cargo test` ile doğrudan test edilir.
//! * C arayüzü ([`ffi`]): yalnızca sınır görevini görür. İşaretçileri
//!   doğrular, Rust tiplerine çevirir, saf katmanı çağırır, sonucu C'nin
//!   anlayacağı biçime (hata kodu + `#[repr(C)]` yapı) geri çevirir ve
//!   panikleri sınırda durdurur.
//!
//! Bu ayrım bilinçli: `unsafe` kodu tek bir dosyada toplamak, gözden
//! geçirilmesi gereken yüzeyi küçültür.

pub mod csv;
pub mod ffi;
pub mod hata;
pub mod ozet;

pub use csv::{CsvTablosu, csv_ayristir};
pub use hata::OzetHatasi;
pub use ozet::{OlcumOzeti, WelfordBirikimi, ozetle};
