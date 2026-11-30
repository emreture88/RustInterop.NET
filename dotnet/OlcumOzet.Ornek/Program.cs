// Rust kütüphanesini .NET'ten kullanmanın kısa turu.
// Çalıştırmak için: docker compose run --rm ornek

using System.Globalization;
using System.Runtime.InteropServices;
using OlcumOzet;
using OlcumOzet.Yonetilen;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine($"Rust kütüphanesi sürümü : {RustOzetleyici.Surum}");
Console.WriteLine($"Platform                : {RuntimeInformation.OSDescription} / {RuntimeInformation.ProcessArchitecture}");
Console.WriteLine($".NET                    : {RuntimeInformation.FrameworkDescription}");
Console.WriteLine();

// 1) Büyük bir dizinin özeti. Dizi Rust'a kopyalanmadan, adresiyle verilir.
var rastgele = new Random(2024);
double[] basinclar = new double[1_000_000];
for (int i = 0; i < basinclar.Length; i++)
{
    // 4 bar civarında, küçük gürültülü bir basınç sensörü.
    basinclar[i] = 4.0 + (rastgele.NextDouble() - 0.5) * 0.2;
}

OlcumOzeti rustOzeti = RustOzetleyici.Ozetle(basinclar);
OlcumOzeti csharpOzeti = CSharpOzetleyici.Ozetle(basinclar);
Console.WriteLine("1) 1.000.000 basınç ölçümü");
Yazdir("Rust", rustOzeti);
Yazdir("C#  ", csharpOzeti);
Console.WriteLine($"   İki sonuç birebir aynı mı? {(rustOzeti == csharpOzeti ? "evet" : "hayır")}");
Console.WriteLine();

// 2) Dizinin bir parçası: Span dilimlemesi de kopya üretmez.
OlcumOzeti ilkBin = RustOzetleyici.Ozetle(basinclar.AsSpan(0, 1000));
Console.WriteLine("2) Aynı dizinin ilk 1000 elemanı (Span dilimi)");
Yazdir("Rust", ilkBin);
Console.WriteLine();

// 3) Türkçe Excel'in ürettiği biçimde CSV: noktalı virgül ayırıcı, ondalık virgül,
//    Türkçe karakterli başlıklar, bir boş hücre.
const string csv = """
    dakika;sıcaklık_°C;basınç_bar;nem_%
    0;21,5;4,01;45
    1;21,7;4,03;
    2;22,0;3,98;47
    3;22,4;4,05;46
    """;

Console.WriteLine("3) CSV (';' ayırıcı, ondalık virgül)");
using (RustCsvTablosu tablo = RustOzetleyici.CsvOku(csv, ';'))
{
    // `using` bitince SafeHandle Dispose edilir ve Rust tablosu serbest bırakılır.
    Console.WriteLine($"   Sütunlar: {string.Join(", ", tablo.SutunAdlari)}");
    foreach (string ad in tablo.SutunAdlari.Skip(1))
    {
        Yazdir(ad, tablo.SutunOzeti(ad));
    }
}
Console.WriteLine();

// 4) Hatalar .NET istisnası olarak gelir; mesaj Rust'tan, iş parçacığına özel olarak alınır.
Console.WriteLine("4) Hata yönetimi");
Dene("Boş dizi", () => RustOzetleyici.Ozetle(ReadOnlySpan<double>.Empty));
Dene("NaN içeren dizi", () => RustOzetleyici.Ozetle([1.0, 2.0, double.NaN]));
Dene("Eksik hücreli CSV", () => RustOzetleyici.CsvOku("a,b\n1,2\n3\n").Dispose());
Dene("Geçersiz UTF-8", () => RustOzetleyici.CsvOku([(byte)'a', (byte)'\n', 0xFF]).Dispose());
Dene("Olmayan sütun", () =>
{
    using var tablo = RustOzetleyici.CsvOku("a\n1\n");
    tablo.SutunOzeti(3);
});
Dene("Dispose sonrası kullanım", () =>
{
    var tablo = RustOzetleyici.CsvOku("a\n1\n");
    tablo.Dispose();
    tablo.SutunOzeti(0);
});
Dene("Rust'ta panik", RustOzetleyici.PanikSiniriniDene);
Console.WriteLine($"   Panikten sonra süreç ayakta, sonraki çağrı: ortalama = {RustOzetleyici.Ozetle([1.0, 3.0]).Ortalama}");

static void Yazdir(string etiket, OlcumOzeti o) =>
    Console.WriteLine(
        $"   {etiket}: adet={o.Adet} ort={o.Ortalama:F6} min={o.EnKucuk:F4} max={o.EnBuyuk:F4} " +
        $"std={o.StandartSapma:F6} p50={o.P50:F4} p90={o.P90:F4} p95={o.P95:F4} p99={o.P99:F4}");

static void Dene(string baslik, Action islem)
{
    try
    {
        islem();
        Console.WriteLine($"   {baslik}: hata beklenirken çağrı başarılı oldu!");
    }
    catch (Exception hata)
    {
        Console.WriteLine($"   {baslik} -> {hata.GetType().Name}: {hata.Message}");
    }
}
