using System.Globalization;
using System.Text;
using System.Text.Unicode;

namespace OlcumOzet.Yonetilen;

/// <summary>
/// Aynı işin saf C# uygulaması. İki amaçla var:
/// <list type="number">
///   <item>Testlerde Rust sürümünün doğruluğunu karşılaştırmak (aynı girdi, aynı sonuç).</item>
///   <item>Benchmark'ta "Rust'a gerçekten gerek var mı?" sorusunu dürüstçe cevaplamak.</item>
/// </list>
/// Algoritmalar ve işlem sırası Rust'taki <c>ozet.rs</c> ve <c>csv.rs</c> ile aynı tutuldu.
/// Bu sınıfa "yavaş olsun" diye kötü kod yazılmadı; sıradan, özenli C# kodu.
/// </summary>
public static class CSharpOzetleyici
{
    /// <summary>Dizinin özetini saf C# ile hesaplar.</summary>
    public static OlcumOzeti Ozetle(ReadOnlySpan<double> olcumler)
    {
        if (olcumler.IsEmpty)
        {
            throw new ArgumentException("Özetlenecek değer yok.", nameof(olcumler));
        }

        // Welford: Rust'taki WelfordBirikimi::ekle ile aynı adımlar.
        long adet = 0;
        double ortalama = 0;
        double sapmaKareleriToplami = 0;
        double enKucuk = double.PositiveInfinity;
        double enBuyuk = double.NegativeInfinity;

        for (int i = 0; i < olcumler.Length; i++)
        {
            double deger = olcumler[i];
            if (!double.IsFinite(deger))
            {
                throw new ArgumentException($"{i}. indeksteki değer NaN veya sonsuz.", nameof(olcumler));
            }

            adet++;
            double oncekiFark = deger - ortalama;
            ortalama += oncekiFark / adet;
            double yeniFark = deger - ortalama;
            sapmaKareleriToplami += oncekiFark * yeniFark;

            if (deger < enKucuk)
            {
                enKucuk = deger;
            }
            if (deger > enBuyuk)
            {
                enBuyuk = deger;
            }
        }

        double standartSapma = adet < 2 ? 0 : Math.Sqrt(sapmaKareleriToplami / (adet - 1));

        // Yüzdelikler için sıralı kopya. GC.AllocateUninitializedArray, diziyi
        // sıfırlamadan ayırır; zaten hemen üzerine yazacağız.
        double[] sirali = GC.AllocateUninitializedArray<double>(olcumler.Length);
        olcumler.CopyTo(sirali);
        Array.Sort(sirali);

        return new OlcumOzeti(
            adet, ortalama, enKucuk, enBuyuk, standartSapma,
            Yuzdelik(sirali, 0.50),
            Yuzdelik(sirali, 0.90),
            Yuzdelik(sirali, 0.95),
            Yuzdelik(sirali, 0.99));
    }

    /// <summary>Doğrusal ara değerlemeli yüzdelik (Rust'taki <c>yuzdelik</c> ile aynı).</summary>
    internal static double Yuzdelik(double[] sirali, double oran)
    {
        double konum = oran * (sirali.Length - 1);
        int altIndeks = (int)Math.Floor(konum);
        int ustIndeks = (int)Math.Ceiling(konum);
        double kesir = konum - altIndeks;

        double alt = sirali[altIndeks];
        double ust = sirali[ustIndeks];
        return alt + (ust - alt) * kesir;
    }

    /// <summary>UTF-8 CSV metnini saf C# ile ayrıştırır.</summary>
    public static YonetilenCsvTablosu CsvOku(ReadOnlySpan<byte> utf8Metin, char ayirici = ',')
        => YonetilenCsvTablosu.Ayristir(utf8Metin, RustOzetleyici.AyiriciyiDogrula(ayirici));

    /// <summary>.NET string'indeki CSV metnini saf C# ile ayrıştırır.</summary>
    public static YonetilenCsvTablosu CsvOku(string metin, char ayirici = ',')
    {
        ArgumentNullException.ThrowIfNull(metin);
        return CsvOku(Encoding.UTF8.GetBytes(metin), ayirici);
    }
}

/// <summary>Tamamen yönetilen bellekte duran CSV tablosu.</summary>
public sealed class YonetilenCsvTablosu : ICsvTablosu
{
    private readonly List<double>[] _sutunlar;

    private YonetilenCsvTablosu(string[] sutunAdlari, List<double>[] sutunlar)
    {
        SutunAdlari = sutunAdlari;
        _sutunlar = sutunlar;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SutunAdlari { get; }

    /// <summary>Sütundaki ham değerler (testler için).</summary>
    public IReadOnlyList<double> SutunDegerleri(int indeks) => _sutunlar[indeks];

    /// <inheritdoc />
    public OlcumOzeti SutunOzeti(int indeks)
    {
        if ((uint)indeks >= (uint)_sutunlar.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(indeks),
                $"{indeks} numaralı sütun yok; tabloda {_sutunlar.Length} sütun var.");
        }
        return CSharpOzetleyici.Ozetle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_sutunlar[indeks]));
    }

    /// <inheritdoc />
    public OlcumOzeti SutunOzeti(string ad) => SutunOzeti(SutunArama.IndeksBul(SutunAdlari, ad));

    /// <summary>Yönetilen bellekte olduğu için yapacak bir şey yok; arayüz uyumu için var.</summary>
    public void Dispose()
    {
    }

    internal static YonetilenCsvTablosu Ayristir(ReadOnlySpan<byte> metin, byte ayirici)
    {
        // Rust'taki std::str::from_utf8 doğrulamasının karşılığı.
        if (!Utf8.IsValid(metin))
        {
            throw new ArgumentException("Metin geçerli UTF-8 değil.", nameof(metin));
        }

        bool ondalikVirgulKabul = ayirici != (byte)',';
        string[]? sutunAdlari = null;
        List<double>[] sutunlar = [];
        Span<byte> cevirmeTamponu = stackalloc byte[64];

        int satirNo = 0;
        while (!metin.IsEmpty)
        {
            satirNo++;
            int satirSonu = metin.IndexOf((byte)'\n');
            ReadOnlySpan<byte> satir = satirSonu < 0 ? metin : metin[..satirSonu];
            metin = satirSonu < 0 ? ReadOnlySpan<byte>.Empty : metin[(satirSonu + 1)..];

            if (AsciiBosluklariKirp(satir).IsEmpty)
            {
                continue;
            }

            if (sutunAdlari is null)
            {
                sutunAdlari = BaslikAyristir(satir, ayirici);
                sutunlar = new List<double>[sutunAdlari.Length];
                for (int i = 0; i < sutunlar.Length; i++)
                {
                    sutunlar[i] = [];
                }
                continue;
            }

            int hucreSayisi = 0;
            ReadOnlySpan<byte> kalan = satir;
            while (true)
            {
                int ayiriciKonumu = kalan.IndexOf(ayirici);
                ReadOnlySpan<byte> hucre = ayiriciKonumu < 0 ? kalan : kalan[..ayiriciKonumu];
                int sutunIndeksi = hucreSayisi++;

                if (sutunIndeksi < sutunlar.Length)
                {
                    hucre = AsciiBosluklariKirp(hucre);
                    if (!hucre.IsEmpty)
                    {
                        sutunlar[sutunIndeksi].Add(HucreyiSayiyaCevir(hucre, ondalikVirgulKabul, cevirmeTamponu, satirNo, sutunIndeksi));
                    }
                }

                if (ayiriciKonumu < 0)
                {
                    break;
                }
                kalan = kalan[(ayiriciKonumu + 1)..];
            }

            if (hucreSayisi != sutunlar.Length)
            {
                throw new FormatException($"CSV {satirNo}. satır: {sutunlar.Length} hücre bekleniyordu, {hucreSayisi} bulundu");
            }
        }

        if (sutunAdlari is null)
        {
            throw new ArgumentException("Özetlenecek değer yok.", nameof(metin));
        }
        return new YonetilenCsvTablosu(sutunAdlari, sutunlar);
    }

    private static string[] BaslikAyristir(ReadOnlySpan<byte> satir, byte ayirici)
    {
        var adlar = new List<string>();
        while (true)
        {
            int ayiriciKonumu = satir.IndexOf(ayirici);
            ReadOnlySpan<byte> hucre = ayiriciKonumu < 0 ? satir : satir[..ayiriciKonumu];
            adlar.Add(Encoding.UTF8.GetString(AsciiBosluklariKirp(hucre)));
            if (ayiriciKonumu < 0)
            {
                return [.. adlar];
            }
            satir = satir[(ayiriciKonumu + 1)..];
        }
    }

    private static double HucreyiSayiyaCevir(
        ReadOnlySpan<byte> hucre, bool ondalikVirgulKabul, Span<byte> tampon, int satirNo, int sutunIndeksi)
    {
        ReadOnlySpan<byte> ayrisacak = hucre;
        if (ondalikVirgulKabul && hucre.Contains((byte)','))
        {
            // Kısa hücreler (neredeyse hepsi) yığındaki tamponu kullanır; nadir uzun
            // hücre için yeni dizi ayırırız.
            Span<byte> kopya = hucre.Length <= tampon.Length ? tampon[..hucre.Length] : new byte[hucre.Length];
            hucre.CopyTo(kopya);
            kopya.Replace((byte)',', (byte)'.');
            ayrisacak = kopya;
        }

        // .NET 8 ile gelen UTF-8 aşırı yüklemesi: baytları string'e çevirmeden ayrıştırır.
        if (!double.TryParse(ayrisacak, NumberStyles.Float, CultureInfo.InvariantCulture, out double deger))
        {
            throw new FormatException(
                $"CSV {satirNo}. satır: '{Encoding.UTF8.GetString(hucre)}' sayıya çevrilemedi ({sutunIndeksi + 1}. sütun)");
        }
        if (!double.IsFinite(deger))
        {
            throw new FormatException(
                $"CSV {satirNo}. satır: '{Encoding.UTF8.GetString(hucre)}' sonlu bir sayı değil ({sutunIndeksi + 1}. sütun)");
        }
        return deger;
    }

    /// <summary>
    /// Rust'taki <c>trim_ascii</c> ile aynı karakterleri kırpar: boşluk, \t, \n, \f, \r.
    /// (.NET'in Ascii.Trim'i \v'yi de kırptığı için birebir uyum adına kendimiz yazdık.)
    /// </summary>
    private static ReadOnlySpan<byte> AsciiBosluklariKirp(ReadOnlySpan<byte> metin)
    {
        int bas = 0;
        int son = metin.Length;
        while (bas < son && BoslukMu(metin[bas]))
        {
            bas++;
        }
        while (son > bas && BoslukMu(metin[son - 1]))
        {
            son--;
        }
        return metin[bas..son];

        static bool BoslukMu(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\f' or (byte)'\r';
    }
}
