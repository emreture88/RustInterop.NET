using System.Globalization;
using System.Text;
using OlcumOzet.Yonetilen;

namespace OlcumOzet.Tests;

/// <summary>
/// Rust ve C# uygulamalarının aynı girdiye aynı sonucu verdiğini doğrular.
/// İki taraf aynı algoritmayı aynı işlem sırasıyla uyguladığı için sonuçların
/// bit düzeyinde eşit olmasını bekliyoruz; tolerans kullanmıyoruz.
/// </summary>
public class EsdegerlikTestleri
{
    public static TheoryData<int, int> Boyutlar => new()
    {
        { 1, 1 },
        { 2, 2 },
        { 7, 3 },
        { 100, 4 },
        { 10_001, 5 },
        { 250_000, 6 },
    };

    [Theory]
    [MemberData(nameof(Boyutlar))]
    public void Ozet_iki_uygulamada_birebir_ayni(int adet, int tohum)
    {
        double[] veri = RastgeleOlcumler(adet, tohum);

        OlcumOzeti rust = RustOzetleyici.Ozetle(veri);
        OlcumOzeti csharp = CSharpOzetleyici.Ozetle(veri);

        Assert.Equal(csharp, rust);
    }

    [Fact]
    public void Buyuk_ve_birbirine_yakin_degerlerde_de_ayni()
    {
        double[] veri = Enumerable.Range(0, 50_000).Select(i => 1e9 + (i % 10) * 0.1).ToArray();
        Assert.Equal(CSharpOzetleyici.Ozetle(veri), RustOzetleyici.Ozetle(veri));
    }

    [Fact]
    public void Hatali_girdilerde_ayni_istisna_tipleri()
    {
        AyniIstisna<ArgumentException>(ReadOnlySpan<double>.Empty.ToArray());
        AyniIstisna<ArgumentException>([1, double.NaN]);
        AyniIstisna<ArgumentException>([double.PositiveInfinity]);

        static void AyniIstisna<T>(double[] veri) where T : Exception
        {
            Assert.Throws<T>(() => RustOzetleyici.Ozetle(veri));
            Assert.Throws<T>(() => CSharpOzetleyici.Ozetle(veri));
        }
    }

    [Theory]
    [InlineData(',', 1_000, 11)]
    [InlineData(';', 1_000, 12)]
    [InlineData('\t', 20_000, 13)]
    public void Csv_iki_uygulamada_birebir_ayni(char ayirici, int satirSayisi, int tohum)
    {
        byte[] csv = RastgeleCsv(satirSayisi, ayirici, tohum);

        using ICsvTablosu rust = RustOzetleyici.CsvOku(csv, ayirici);
        using ICsvTablosu csharp = CSharpOzetleyici.CsvOku(csv, ayirici);

        Assert.Equal(csharp.SutunAdlari, rust.SutunAdlari);
        for (int i = 0; i < rust.SutunAdlari.Count; i++)
        {
            Assert.Equal(csharp.SutunOzeti(i), rust.SutunOzeti(i));
        }
    }

    [Theory]
    [InlineData("a,b\n1,2\n3\n", typeof(FormatException))]
    [InlineData("a\n1\nx\n", typeof(FormatException))]
    [InlineData("a\nNaN\n", typeof(FormatException))]
    [InlineData("a\ninf\n", typeof(FormatException))]
    [InlineData("a\n1,5\n", typeof(FormatException))]
    [InlineData("   \n\n", typeof(ArgumentException))]
    public void Hatali_csvde_ayni_istisna_tipleri(string metin, Type beklenen)
    {
        Assert.IsType(beklenen, Record.Exception(() => RustOzetleyici.CsvOku(metin).Dispose()));
        Assert.IsType(beklenen, Record.Exception(() => CSharpOzetleyici.CsvOku(metin).Dispose()));
    }

    [Theory]
    [InlineData("a\n+1.5\n")]
    [InlineData("a\n.5\n")]
    [InlineData("a\n5.\n")]
    [InlineData("a\n1e3\n")]
    [InlineData("a\n-2.5E-3\n")]
    [InlineData("a\n  7  \n")]
    [InlineData("a\n0.1\n0.2\n0.30000000000000004\n")]
    public void Sayi_bicimleri_ayni_yorumlanir(string metin)
    {
        using var rust = RustOzetleyici.CsvOku(metin);
        using var csharp = CSharpOzetleyici.CsvOku(metin);
        Assert.Equal(csharp.SutunOzeti(0), rust.SutunOzeti(0));
    }

    internal static double[] RastgeleOlcumler(int adet, int tohum)
    {
        var rastgele = new Random(tohum);
        var veri = new double[adet];
        for (int i = 0; i < adet; i++)
        {
            // Farklı büyüklüklerde, negatifleri de olan, tekrar eden değerler içeren bir karışım.
            veri[i] = (rastgele.NextDouble() - 0.3) * Math.Pow(10, rastgele.Next(-3, 6));
            if (i % 17 == 0)
            {
                veri[i] = Math.Round(veri[i]);
            }
        }
        return veri;
    }

    internal static byte[] RastgeleCsv(int satirSayisi, char ayirici, int tohum)
    {
        var rastgele = new Random(tohum);
        var metin = new StringBuilder();
        metin.Append("zaman_s").Append(ayirici).Append("sıcaklık").Append(ayirici).Append("akım_A\n");
        for (int i = 0; i < satirSayisi; i++)
        {
            metin.Append(i).Append(ayirici);
            metin.Append(Bicimle(20 + rastgele.NextDouble() * 5)).Append(ayirici);
            if (i % 10 != 3)
            {
                metin.Append(Bicimle(rastgele.NextDouble() * 12.5)); // arada boş hücre
            }
            metin.Append('\n');
        }
        return Encoding.UTF8.GetBytes(metin.ToString());

        string Bicimle(double deger)
        {
            string yazi = deger.ToString("R", CultureInfo.InvariantCulture);
            return ayirici == ',' ? yazi : yazi.Replace('.', ',');
        }
    }
}
