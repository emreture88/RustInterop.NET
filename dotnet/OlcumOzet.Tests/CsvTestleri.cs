using System.Text;

namespace OlcumOzet.Tests;

public class CsvTestleri
{
    [Fact]
    public void Turkce_basliklar_UTF8_olarak_gidip_gelir()
    {
        const string metin = "sıcaklık_°C;basınç_bar;ağırlık_kg\n21,5;1,013;3\n22,5;1,020;4\n";
        using RustCsvTablosu tablo = RustOzetleyici.CsvOku(metin, ';');

        Assert.Equal(new[] { "sıcaklık_°C", "basınç_bar", "ağırlık_kg" }, tablo.SutunAdlari);
        Assert.Equal(22.0, tablo.SutunOzeti("sıcaklık_°C").Ortalama, 12);
        Assert.Equal(1.0165, tablo.SutunOzeti(1).Ortalama, 12);
    }

    [Fact]
    public void Bayt_asiri_yuklemesi_ve_Windows_satir_sonlari()
    {
        byte[] baytlar = Encoding.UTF8.GetBytes("a,b\r\n1,10\r\n2,20\r\n");
        using RustCsvTablosu tablo = RustOzetleyici.CsvOku(baytlar);
        Assert.Equal(new[] { "a", "b" }, tablo.SutunAdlari);
        Assert.Equal(15.0, tablo.SutunOzeti("b").Ortalama);
    }

    [Fact]
    public void Eksik_hucre_FormatException_ve_satir_numarasi()
    {
        var hata = Assert.Throws<FormatException>(() => RustOzetleyici.CsvOku("a,b\n1,2\n3\n"));
        Assert.Contains("3. satır", hata.Message);
    }

    [Fact]
    public void Sayi_olmayan_hucre_FormatException()
    {
        var hata = Assert.Throws<FormatException>(() => RustOzetleyici.CsvOku("a\n1\nabc\n"));
        Assert.Contains("'abc'", hata.Message);
    }

    [Fact]
    public void Gecersiz_UTF8_ArgumentException()
    {
        var hata = Assert.Throws<ArgumentException>(() => RustOzetleyici.CsvOku([(byte)'a', (byte)'\n', 0xC3, 0x28]));
        Assert.Contains("UTF-8", hata.Message);
    }

    [Fact]
    public void Gecersiz_ayirici_Rust_cagrilmadan_reddedilir()
    {
        Assert.Throws<ArgumentException>(() => RustOzetleyici.CsvOku("a\n1", 'ş'));
    }

    [Fact]
    public void Olmayan_sutun_indeksi_ve_adi()
    {
        using RustCsvTablosu tablo = RustOzetleyici.CsvOku("a\n1\n");
        Assert.Throws<ArgumentOutOfRangeException>(() => tablo.SutunOzeti(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => tablo.SutunOzeti(-1));
        Assert.Throws<KeyNotFoundException>(() => tablo.SutunOzeti("yok"));
    }

    [Fact]
    public void Bos_sutun_ozeti_ArgumentException()
    {
        using RustCsvTablosu tablo = RustOzetleyici.CsvOku("a,b\n1,\n2,\n");
        Assert.Throws<ArgumentException>(() => tablo.SutunOzeti("b"));
    }

    [Fact]
    public void Dispose_iki_kez_guvenli_sonrasinda_kullanim_ObjectDisposedException()
    {
        RustCsvTablosu tablo = RustOzetleyici.CsvOku("a\n1\n");
        tablo.Dispose();
        tablo.Dispose(); // ikinci kez: hiçbir şey olmaz, Rust'ta double free yok

        // SafeHandle kapalı olduğu için çağrı Rust'a hiç ulaşmaz.
        Assert.Throws<ObjectDisposedException>(() => tablo.SutunOzeti(0));
    }

    [Fact]
    public void Dispose_edilmeyen_tablolar_sonlandirici_ile_temizlenir()
    {
        // Burada sızıntıyı ölçemiyoruz ama sonlandırıcı yolunun çökmeden çalıştığını görüyoruz.
        static void TabloAcVeUnut()
        {
            for (int i = 0; i < 1000; i++)
            {
                _ = RustOzetleyici.CsvOku("a,b\n1,2\n");
            }
        }

        TabloAcVeUnut();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
