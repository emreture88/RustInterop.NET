//! Başlık satırı olan, yalnızca sayısal sütunlardan oluşan basit CSV ayrıştırıcısı.
//!
//! Kurallar (C# tarafındaki eşi `YonetilenCsvTablosu` ile aynı):
//!
//! * İlk boş olmayan satır başlıktır; sütun adlarını verir.
//! * Satırlar `\n` ile ayrılır, satır sonundaki `\r` atılır (Windows dosyaları).
//! * Tamamen boş (veya yalnızca boşluk içeren) satırlar atlanır.
//! * Her veri satırında başlıktaki kadar hücre olmalıdır.
//! * Boş hücre "ölçüm yok" demektir ve atlanır; sütunlar farklı uzunlukta olabilir.
//! * Ayırıcı virgül değilse (ör. `;`), hücredeki virgül ondalık ayırıcı kabul
//!   edilir. Türkçe Excel'in ürettiği `12,5;13,1` biçimi böylece okunabilir.
//! * Tırnaklı hücreler desteklenmez. Bu bir örnek projedir; gerçek dünyada
//!   tırnak, kaçış karakteri ve çok satırlı hücreler için `csv` crate'i kullanın.

use crate::hata::OzetHatasi;
use crate::ozet::{OlcumOzeti, ozetle};

/// Ayrıştırılmış tablo. Sütunlar ayrı `Vec<f64>` olarak tutulur
/// (sütun yönelimli düzen); her sütunun özeti doğrudan dilim üzerinden alınır.
#[derive(Debug, Clone, PartialEq)]
pub struct CsvTablosu {
    sutun_adlari: Vec<String>,
    sutunlar: Vec<Vec<f64>>,
}

impl CsvTablosu {
    pub fn sutun_sayisi(&self) -> usize {
        self.sutun_adlari.len()
    }

    pub fn sutun_adi(&self, indeks: usize) -> Result<&str, OzetHatasi> {
        self.sutun_adlari
            .get(indeks)
            .map(String::as_str)
            .ok_or(OzetHatasi::SutunBulunamadi { indeks, sutun_sayisi: self.sutun_sayisi() })
    }

    pub fn sutun_degerleri(&self, indeks: usize) -> Result<&[f64], OzetHatasi> {
        self.sutunlar
            .get(indeks)
            .map(Vec::as_slice)
            .ok_or(OzetHatasi::SutunBulunamadi { indeks, sutun_sayisi: self.sutun_sayisi() })
    }

    pub fn sutun_ozeti(&self, indeks: usize) -> Result<OlcumOzeti, OzetHatasi> {
        ozetle(self.sutun_degerleri(indeks)?)
    }
}

/// UTF-8 metni ayrıştırır. `ayirici` tek baytlık bir ASCII karakter olmalıdır.
pub fn csv_ayristir(metin: &str, ayirici: u8) -> Result<CsvTablosu, OzetHatasi> {
    if !ayirici.is_ascii() || ayirici == b'\n' || ayirici == b'\r' || ayirici == b'.' {
        return Err(OzetHatasi::GecersizArguman("ayırıcı tek baytlık bir ASCII karakter olmalı ve '.', '\\r', '\\n' olamaz"));
    }
    let ayirici_karakter = ayirici as char;
    let ondalik_virgul_kabul = ayirici != b',';

    let mut satirlar = metin
        .lines() // `\n` ile böler ve sondaki `\r`'yi atar
        .enumerate()
        .map(|(sira, satir)| (sira + 1, satir))
        .filter(|(_, satir)| !satir.trim_ascii().is_empty());

    let Some((_, baslik)) = satirlar.next() else {
        return Err(OzetHatasi::BosGirdi);
    };

    let sutun_adlari: Vec<String> = baslik
        .split(ayirici_karakter)
        .map(|ad| ad.trim_ascii().to_owned())
        .collect();
    let mut sutunlar: Vec<Vec<f64>> = vec![Vec::new(); sutun_adlari.len()];

    // Ondalık virgülü noktaya çevirmek için tek bir tampon; her hücrede yeni
    // String ayırmamak için tekrar tekrar kullanılır.
    let mut cevirme_tamponu = String::new();

    for (satir_no, satir) in satirlar {
        let mut hucre_sayisi = 0;
        for (sutun_indeksi, hucre) in satir.split(ayirici_karakter).enumerate() {
            hucre_sayisi += 1;
            if sutun_indeksi >= sutun_adlari.len() {
                continue; // sayıyı yine de sayıyoruz; hata aşağıda bildirilecek
            }
            let hucre = hucre.trim_ascii();
            if hucre.is_empty() {
                continue;
            }

            let ayrisacak = if ondalik_virgul_kabul && hucre.contains(',') {
                cevirme_tamponu.clear();
                cevirme_tamponu.extend(hucre.chars().map(|c| if c == ',' { '.' } else { c }));
                cevirme_tamponu.as_str()
            } else {
                hucre
            };

            let deger: f64 = ayrisacak.parse().map_err(|_| OzetHatasi::CsvBicim {
                satir: satir_no,
                aciklama: format!("'{hucre}' sayıya çevrilemedi ({}. sütun)", sutun_indeksi + 1),
            })?;
            if !deger.is_finite() {
                return Err(OzetHatasi::CsvBicim {
                    satir: satir_no,
                    aciklama: format!("'{hucre}' sonlu bir sayı değil ({}. sütun)", sutun_indeksi + 1),
                });
            }
            sutunlar[sutun_indeksi].push(deger);
        }

        if hucre_sayisi != sutun_adlari.len() {
            return Err(OzetHatasi::CsvBicim {
                satir: satir_no,
                aciklama: format!(
                    "{} hücre bekleniyordu, {hucre_sayisi} bulundu",
                    sutun_adlari.len()
                ),
            });
        }
    }

    Ok(CsvTablosu { sutun_adlari, sutunlar })
}

#[cfg(test)]
mod testler {
    use super::*;

    #[test]
    fn virgul_ayiricili_basit_tablo() {
        let tablo = csv_ayristir("a,b\n1,10\n2,20\n3,30\n", b',').unwrap();
        assert_eq!(tablo.sutun_sayisi(), 2);
        assert_eq!(tablo.sutun_adi(1).unwrap(), "b");
        assert_eq!(tablo.sutun_degerleri(0).unwrap(), &[1.0, 2.0, 3.0]);
        assert_eq!(tablo.sutun_ozeti(1).unwrap().ortalama, 20.0);
    }

    #[test]
    fn noktali_virgul_ve_ondalik_virgul_turkce_basliklar() {
        let metin = "sıcaklık_°C; basınç_bar\r\n21,5;1,013\r\n22,0;1,020\r\n";
        let tablo = csv_ayristir(metin, b';').unwrap();
        assert_eq!(tablo.sutun_adi(0).unwrap(), "sıcaklık_°C");
        assert_eq!(tablo.sutun_adi(1).unwrap(), "basınç_bar");
        assert_eq!(tablo.sutun_degerleri(0).unwrap(), &[21.5, 22.0]);
        assert_eq!(tablo.sutun_degerleri(1).unwrap(), &[1.013, 1.020]);
    }

    #[test]
    fn bos_hucre_ve_bos_satir_atlanir() {
        let tablo = csv_ayristir("\n  \na,b\n1,\n\n,5\n3,6\n", b',').unwrap();
        assert_eq!(tablo.sutun_degerleri(0).unwrap(), &[1.0, 3.0]);
        assert_eq!(tablo.sutun_degerleri(1).unwrap(), &[5.0, 6.0]);
    }

    #[test]
    fn eksik_veya_fazla_hucre_satir_numarasiyla_bildirilir() {
        let hata = csv_ayristir("a,b\n1,2\n3\n", b',').unwrap_err();
        assert!(matches!(hata, OzetHatasi::CsvBicim { satir: 3, .. }), "{hata:?}");
        let hata = csv_ayristir("a,b\n1,2,3\n", b',').unwrap_err();
        assert!(matches!(hata, OzetHatasi::CsvBicim { satir: 2, .. }), "{hata:?}");
    }

    #[test]
    fn sayi_olmayan_hucre_ve_nan_reddedilir() {
        assert!(matches!(
            csv_ayristir("a\n1\nabc\n", b',').unwrap_err(),
            OzetHatasi::CsvBicim { satir: 3, .. }
        ));
        assert!(matches!(
            csv_ayristir("a\nNaN\n", b',').unwrap_err(),
            OzetHatasi::CsvBicim { satir: 2, .. }
        ));
    }

    #[test]
    fn yalnizca_baslik_varsa_sutun_ozeti_bos_girdi_verir() {
        let tablo = csv_ayristir("a,b\n", b',').unwrap();
        assert_eq!(tablo.sutun_ozeti(0), Err(OzetHatasi::BosGirdi));
    }

    #[test]
    fn bos_metin_ve_gecersiz_ayirici() {
        assert_eq!(csv_ayristir("  \n\n", b','), Err(OzetHatasi::BosGirdi));
        assert!(matches!(csv_ayristir("a\n1", 0xC3), Err(OzetHatasi::GecersizArguman(_))));
    }

    #[test]
    fn olmayan_sutun_hatasi() {
        let tablo = csv_ayristir("a\n1\n", b',').unwrap();
        assert_eq!(
            tablo.sutun_ozeti(5),
            Err(OzetHatasi::SutunBulunamadi { indeks: 5, sutun_sayisi: 1 })
        );
    }
}
