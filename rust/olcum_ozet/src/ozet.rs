//! Ölçüm dizisinin özetini çıkaran saf Rust kodu. Burada hiç `unsafe` yok.

use crate::hata::OzetHatasi;

/// Bir ölçüm dizisinin özeti.
///
/// `#[repr(C)]` sayesinde alanlar bellekte tam yazıldığı sırayla ve C
/// derleyicisinin kullanacağı hizalamayla dizilir. .NET tarafındaki
/// `[StructLayout(LayoutKind.Sequential)]` yapı bu düzenin birebir aynısıdır;
/// bu yüzden yapı sınırdan hiç dönüştürülmeden, bayt bayt kopyalanarak geçer.
///
/// Alan sırasını veya tipini değiştirirseniz .NET tarafını da aynı anda
/// değiştirmeniz gerekir. Aksi halde derleyici uyarmaz, değerler sessizce
/// yanlış okunur.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct OlcumOzeti {
    pub adet: u64,
    pub ortalama: f64,
    pub en_kucuk: f64,
    pub en_buyuk: f64,
    /// Örneklem standart sapması (n - 1 ile bölünür). Tek değer varsa 0.
    pub standart_sapma: f64,
    pub p50: f64,
    pub p90: f64,
    pub p95: f64,
    pub p99: f64,
}

/// Welford yöntemiyle tek geçişte ortalama ve varyans biriktirir.
///
/// Klasik "kareler toplamı eksi toplamın karesi" formülü, değerler büyük ve
/// birbirine yakın olduğunda (ör. 1_000_000.1, 1_000_000.2 ...) iki büyük
/// sayının farkını aldığı için ciddi hassasiyet kaybeder. Welford her adımda
/// ortalamadan sapmayı güncellediği için bu sorunu yaşamaz ve veriyi yalnızca
/// bir kez dolaşır.
#[derive(Debug, Clone, Copy)]
pub struct WelfordBirikimi {
    adet: u64,
    ortalama: f64,
    /// Ortalamadan sapmaların karelerinin toplamı.
    sapma_kareleri_toplami: f64,
    en_kucuk: f64,
    en_buyuk: f64,
}

impl Default for WelfordBirikimi {
    fn default() -> Self {
        Self::yeni()
    }
}

impl WelfordBirikimi {
    pub fn yeni() -> Self {
        Self {
            adet: 0,
            ortalama: 0.0,
            sapma_kareleri_toplami: 0.0,
            en_kucuk: f64::INFINITY,
            en_buyuk: f64::NEG_INFINITY,
        }
    }

    /// Bir değer ekler. İşlem sırası .NET'teki eşiyle aynı tutuldu; böylece
    /// iki uygulama aynı girdiye bit düzeyinde aynı sonucu verir.
    #[inline]
    pub fn ekle(&mut self, deger: f64) {
        self.adet += 1;
        let onceki_fark = deger - self.ortalama;
        self.ortalama += onceki_fark / self.adet as f64;
        let yeni_fark = deger - self.ortalama;
        self.sapma_kareleri_toplami += onceki_fark * yeni_fark;

        if deger < self.en_kucuk {
            self.en_kucuk = deger;
        }
        if deger > self.en_buyuk {
            self.en_buyuk = deger;
        }
    }

    pub fn adet(&self) -> u64 {
        self.adet
    }

    pub fn ortalama(&self) -> f64 {
        self.ortalama
    }

    /// Örneklem standart sapması. İki değerden azsa sapma tanımsızdır; 0 döneriz.
    pub fn standart_sapma(&self) -> f64 {
        if self.adet < 2 {
            0.0
        } else {
            (self.sapma_kareleri_toplami / (self.adet - 1) as f64).sqrt()
        }
    }
}

/// Dizinin tam özetini çıkarır.
///
/// Ortalama ve sapma tek geçişte hesaplanır. Yüzdelikler için ise dizinin
/// sıralı bir kopyası gerekir; bu, işin en pahalı kısmıdır (O(n log n)) ve
/// n adet f64 kadar ek bellek ister. Girdi dizisine dokunulmaz.
pub fn ozetle(veri: &[f64]) -> Result<OlcumOzeti, OzetHatasi> {
    if veri.is_empty() {
        return Err(OzetHatasi::BosGirdi);
    }

    let mut birikim = WelfordBirikimi::yeni();
    for (indeks, &deger) in veri.iter().enumerate() {
        if !deger.is_finite() {
            return Err(OzetHatasi::GecersizDeger { indeks });
        }
        birikim.ekle(deger);
    }

    let mut sirali = veri.to_vec();
    // f64 için `Ord` yok, çünkü NaN hiçbir şeyle karşılaştırılamaz. NaN'ları
    // yukarıda elediğimiz için `total_cmp` burada sıradan bir karşılaştırma gibi
    // davranır. Kararsız (unstable) sıralama ek bellek ayırmadığı için daha hızlıdır.
    sirali.sort_unstable_by(f64::total_cmp);

    Ok(OlcumOzeti {
        adet: birikim.adet(),
        ortalama: birikim.ortalama(),
        en_kucuk: birikim.en_kucuk,
        en_buyuk: birikim.en_buyuk,
        standart_sapma: birikim.standart_sapma(),
        p50: yuzdelik(&sirali, 0.50),
        p90: yuzdelik(&sirali, 0.90),
        p95: yuzdelik(&sirali, 0.95),
        p99: yuzdelik(&sirali, 0.99),
    })
}

/// Sıralı dizide doğrusal ara değerlemeli yüzdelik.
///
/// NumPy'ın varsayılanı ve Excel'in YÜZDEBİRLİK.DHL (PERCENTILE.INC)
/// fonksiyonuyla aynı tanım: konum = oran * (n - 1). Konum iki indeksin
/// arasına düşerse iki değer arasında doğrusal ara değer alınır.
pub fn yuzdelik(sirali: &[f64], oran: f64) -> f64 {
    debug_assert!(!sirali.is_empty());
    debug_assert!((0.0..=1.0).contains(&oran));

    let konum = oran * (sirali.len() - 1) as f64;
    let alt_indeks = konum.floor() as usize;
    let ust_indeks = konum.ceil() as usize;
    let kesir = konum - alt_indeks as f64;

    let alt = sirali[alt_indeks];
    let ust = sirali[ust_indeks];
    alt + (ust - alt) * kesir
}

#[cfg(test)]
mod testler {
    use super::*;

    fn yakin(beklenen: f64, gercek: f64) {
        let fark = (beklenen - gercek).abs();
        assert!(fark <= 1e-12 * beklenen.abs().max(1.0), "beklenen {beklenen}, gelen {gercek}");
    }

    #[test]
    fn bilinen_dizi_icin_dogru_ozet() {
        // Ortalaması 5, kareler toplamı 32 olan klasik örnek.
        let ozet = ozetle(&[2.0, 4.0, 4.0, 4.0, 5.0, 5.0, 7.0, 9.0]).unwrap();
        assert_eq!(ozet.adet, 8);
        yakin(5.0, ozet.ortalama);
        assert_eq!(ozet.en_kucuk, 2.0);
        assert_eq!(ozet.en_buyuk, 9.0);
        yakin((32.0f64 / 7.0).sqrt(), ozet.standart_sapma);
        yakin(4.5, ozet.p50);
        // konum = 0.9 * 7 = 6.3 -> 7 + (9 - 7) * 0.3
        yakin(7.6, ozet.p90);
    }

    #[test]
    fn tek_deger_icin_sapma_sifir_ve_yuzdelikler_ayni() {
        let ozet = ozetle(&[42.5]).unwrap();
        assert_eq!(ozet.adet, 1);
        assert_eq!(ozet.standart_sapma, 0.0);
        assert_eq!(ozet.p50, 42.5);
        assert_eq!(ozet.p99, 42.5);
    }

    #[test]
    fn bos_dizi_reddedilir() {
        assert_eq!(ozetle(&[]), Err(OzetHatasi::BosGirdi));
    }

    #[test]
    fn nan_ve_sonsuz_reddedilir_ve_indeks_bildirilir() {
        assert_eq!(ozetle(&[1.0, f64::NAN]), Err(OzetHatasi::GecersizDeger { indeks: 1 }));
        assert_eq!(
            ozetle(&[f64::INFINITY, 1.0]),
            Err(OzetHatasi::GecersizDeger { indeks: 0 })
        );
    }

    #[test]
    fn girdi_sirasi_sonucu_degistirmez_ve_girdi_bozulmaz() {
        let veri = vec![9.0, 1.0, 5.0, 3.0, 7.0];
        let kopya = veri.clone();
        let ozet = ozetle(&veri).unwrap();
        assert_eq!(veri, kopya, "ozetle girdiyi sıralamamalı");
        assert_eq!(ozet.p50, 5.0);
    }

    #[test]
    fn welford_buyuk_ve_yakin_degerlerde_hassas_kalir() {
        // Naif formül bu veride belirgin hata üretir.
        let veri: Vec<f64> = (0..1000).map(|i| 1e9 + (i % 10) as f64 * 0.1).collect();
        let ozet = ozetle(&veri).unwrap();
        // 0, 0.1, ..., 0.9 değerleri eşit sayıda: sapma yaklaşık 0.2874.
        assert!((ozet.standart_sapma - 0.28737).abs() < 1e-4, "{}", ozet.standart_sapma);
    }
}
