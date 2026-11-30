using System.Runtime.CompilerServices;
using OlcumOzet.Yerel;

namespace OlcumOzet.Tests;

public class RustOzetleyiciTestleri
{
    [Fact]
    public void Bilinen_dizi_icin_dogru_ozet()
    {
        OlcumOzeti ozet = RustOzetleyici.Ozetle([2.0, 4.0, 4.0, 4.0, 5.0, 5.0, 7.0, 9.0]);

        Assert.Equal(8, ozet.Adet);
        Assert.Equal(5.0, ozet.Ortalama, 12);
        Assert.Equal(2.0, ozet.EnKucuk);
        Assert.Equal(9.0, ozet.EnBuyuk);
        Assert.Equal(Math.Sqrt(32.0 / 7.0), ozet.StandartSapma, 12);
        Assert.Equal(4.5, ozet.P50, 12);
        Assert.Equal(7.6, ozet.P90, 12);
    }

    [Fact]
    public void Tek_deger()
    {
        OlcumOzeti ozet = RustOzetleyici.Ozetle([42.5]);
        Assert.Equal(1, ozet.Adet);
        Assert.Equal(0.0, ozet.StandartSapma);
        Assert.Equal(42.5, ozet.P99);
    }

    [Fact]
    public void Span_dilimi_kopyasiz_ve_dogru_bolumu_ozetler()
    {
        double[] dizi = [100, 1, 2, 3, 100];
        OlcumOzeti ozet = RustOzetleyici.Ozetle(dizi.AsSpan(1, 3));
        Assert.Equal(3, ozet.Adet);
        Assert.Equal(2.0, ozet.Ortalama);
        Assert.Equal(3.0, ozet.EnBuyuk);
    }

    [Fact]
    public void Bos_dizi_ArgumentException_ve_Rust_mesaji()
    {
        var hata = Assert.Throws<ArgumentException>(() => RustOzetleyici.Ozetle(ReadOnlySpan<double>.Empty));
        Assert.Contains("Özetlenecek değer yok", hata.Message);
    }

    [Fact]
    public void NaN_ve_sonsuz_ArgumentException()
    {
        var hata = Assert.Throws<ArgumentException>(() => RustOzetleyici.Ozetle([1.0, double.NaN]));
        Assert.Contains("1. indeks", hata.Message);
        Assert.Throws<ArgumentException>(() => RustOzetleyici.Ozetle([double.NegativeInfinity]));
    }

    [Fact]
    public void Panik_sinirda_yakalanir_ve_surec_ayakta_kalir()
    {
        var hata = Assert.Throws<RustPanikException>(RustOzetleyici.PanikSiniriniDene);
        Assert.Contains("panik", hata.Message);

        // Panikten sonra kütüphane hâlâ kullanılabilir.
        Assert.Equal(2.0, RustOzetleyici.Ozetle([1.0, 3.0]).Ortalama);
    }

    [Fact]
    public void Surum_bos_degil()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+$", RustOzetleyici.Surum);
    }

    [Fact]
    public void Yerel_yapi_Rust_ile_ayni_boyutta()
    {
        // Rust tarafında da size_of::<OlcumOzeti>() == 72 test ediliyor.
        Assert.Equal(72, Unsafe.SizeOf<YerelOlcumOzeti>());
    }

    [Fact]
    public async Task Paralel_cagrilar_ve_is_parcacigina_ozel_hata_mesajlari()
    {
        // Yarısı başarılı, yarısı hatalı çağrıları aynı anda yapıyoruz. Rust'taki son hata
        // iş parçacığına özel olmasaydı, mesajlar birbirine karışırdı.
        var gorevler = Enumerable.Range(0, 64).Select(i => Task.Run(() =>
        {
            for (int tekrar = 0; tekrar < 200; tekrar++)
            {
                if (i % 2 == 0)
                {
                    double[] veri = Enumerable.Range(0, 100).Select(x => (double)(x + i)).ToArray();
                    Assert.Equal(49.5 + i, RustOzetleyici.Ozetle(veri).Ortalama, 9);
                }
                else
                {
                    double[] veri = new double[i + 1];
                    veri[i] = double.NaN;
                    var hata = Assert.Throws<ArgumentException>(() => RustOzetleyici.Ozetle(veri));
                    Assert.Contains($"{i}. indeks", hata.Message);
                }
            }
        }));
        await Task.WhenAll(gorevler);
    }
}
