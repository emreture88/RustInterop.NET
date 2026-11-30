// Aynı işin saf C# ve Rust sürümlerini karşılaştırır.
//
// Çalıştırmak için (tek başına, makinede başka yük yokken):
//   docker compose run --rm benchmark
// Yalnızca bir grup için:
//   docker compose run --rm benchmark --filter '*Ozet*'

using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using OlcumOzet;
using OlcumOzet.Yonetilen;

BenchmarkSwitcher.FromAssembly(typeof(OzetKarsilastirmasi).Assembly).Run(args);

/// <summary>
/// Dizi özeti: Welford + sıralı kopya + yüzdelikler.
/// 16 elemanda asıl ölçülen şey sınırı geçmenin sabit maliyetidir;
/// büyüdükçe hesaplamanın kendisi baskın hale gelir.
/// </summary>
[MemoryDiagnoser]
public class OzetKarsilastirmasi
{
    private double[] _veri = [];

    [Params(16, 1_000, 1_000_000)]
    public int Adet { get; set; }

    [GlobalSetup]
    public void Hazirla()
    {
        var rastgele = new Random(42);
        _veri = new double[Adet];
        for (int i = 0; i < _veri.Length; i++)
        {
            _veri[i] = 4.0 + (rastgele.NextDouble() - 0.5) * 0.2;
        }
    }

    [Benchmark(Baseline = true, Description = "C#")]
    public OlcumOzeti CSharp() => CSharpOzetleyici.Ozetle(_veri);

    [Benchmark(Description = "Rust")]
    public OlcumOzeti Rust() => RustOzetleyici.Ozetle(_veri);
}

/// <summary>
/// CSV: UTF-8 baytlarından ayrıştırma + üç sütunun her birinin özeti.
/// İki taraf da aynı bayt dizisinden başlar (dosyadan okunmuş gibi).
/// </summary>
[MemoryDiagnoser]
public class CsvKarsilastirmasi
{
    private byte[] _csv = [];

    [Params(100_000)]
    public int SatirSayisi { get; set; }

    [GlobalSetup]
    public void Hazirla()
    {
        var rastgele = new Random(7);
        var metin = new StringBuilder("zaman_s;sıcaklık_C;akım_A\n");
        for (int i = 0; i < SatirSayisi; i++)
        {
            metin.Append(i).Append(';')
                .Append((20 + rastgele.NextDouble() * 5).ToString("F3", CultureInfo.InvariantCulture).Replace('.', ',')).Append(';')
                .Append((rastgele.NextDouble() * 12.5).ToString("F4", CultureInfo.InvariantCulture).Replace('.', ','))
                .Append('\n');
        }
        _csv = Encoding.UTF8.GetBytes(metin.ToString());
    }

    [Benchmark(Baseline = true, Description = "C#")]
    public double CSharp()
    {
        using ICsvTablosu tablo = CSharpOzetleyici.CsvOku(_csv, ';');
        return Topla(tablo);
    }

    [Benchmark(Description = "Rust")]
    public double Rust()
    {
        using ICsvTablosu tablo = RustOzetleyici.CsvOku(_csv, ';');
        return Topla(tablo);
    }

    private static double Topla(ICsvTablosu tablo)
    {
        // Sonucu kullanıyoruz ki JIT işi "gereksiz" diye atmasın.
        double toplam = 0;
        for (int i = 0; i < tablo.SutunAdlari.Count; i++)
        {
            toplam += tablo.SutunOzeti(i).P99;
        }
        return toplam;
    }
}
