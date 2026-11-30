using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using OlcumOzet.Yerel;

namespace OlcumOzet;

/// <summary>
/// Rust kütüphanesinin kullanımı kolay C# yüzü. Çağıran hiçbir işaretçi,
/// hata kodu veya serbest bırakma fonksiyonu görmez.
/// </summary>
public static class RustOzetleyici
{
    /// <summary>Yüklenen Rust kütüphanesinin sürümü.</summary>
    public static string Surum
    {
        get
        {
            // Statik metin: kopyalıyoruz ama serbest BIRAKMIYORUZ.
            nint hamMetin = YerelMetotlar.Surum();
            return Marshal.PtrToStringUTF8(hamMetin) ?? string.Empty;
        }
    }

    /// <summary>
    /// Dizinin özetini Rust tarafında hesaplar. Dizi kopyalanmaz.
    /// </summary>
    /// <exception cref="ArgumentException">Dizi boşsa veya NaN/sonsuz değer içeriyorsa.</exception>
    public static unsafe OlcumOzeti Ozetle(ReadOnlySpan<double> olcumler)
    {
        // `fixed`, Span'in gösterdiği belleği çöp toplayıcının taşımaması için
        // sabitler (pin) ve ilk elemanın adresini verir. Rust aynı belleği okur;
        // ne kopya ne de ara dönüşüm var. Sabitleme blok bitince kalkar, bu yüzden
        // Rust işaretçiyi çağrı sonrası saklamamalıdır (saklamıyor).
        //
        // Span bir dizinin, stackalloc'un veya yerel belleğin parçası olabilir;
        // hepsi aynı yoldan geçer.
        fixed (double* ilkEleman = olcumler)
        {
            int kod = YerelMetotlar.OzetHesapla(ilkEleman, (nuint)olcumler.Length, out YerelOlcumOzeti sonuc);
            HataCevirici.Denetle(kod);
            return sonuc.DisariAktar();
        }
    }

    /// <summary>
    /// UTF-8 baytlarından oluşan CSV metnini Rust tarafında ayrıştırır.
    /// Dosyadan okunan baytlar doğrudan verilebilir; metin .NET string'ine hiç çevrilmez.
    /// </summary>
    /// <param name="utf8Metin">Başlık satırı olan CSV metni (UTF-8).</param>
    /// <param name="ayirici">Hücre ayırıcısı. Virgül dışındaysa ondalık virgül kabul edilir.</param>
    /// <returns>İşi bitince <c>Dispose</c> edilmesi gereken tablo.</returns>
    public static unsafe RustCsvTablosu CsvOku(ReadOnlySpan<byte> utf8Metin, char ayirici = ',')
    {
        byte ayiriciBayti = AyiriciyiDogrula(ayirici);
        CsvTabloTutamaci tutamac;
        fixed (byte* metin = utf8Metin)
        {
            int kod = YerelMetotlar.CsvAyristir(metin, (nuint)utf8Metin.Length, ayiriciBayti, out tutamac);
            if (kod != 0)
            {
                // Hata durumunda tutamaç geçersizdir (0); yine de Dispose etmek doğru alışkanlık.
                tutamac.Dispose();
                HataCevirici.Denetle(kod);
            }
        }
        return new RustCsvTablosu(tutamac);
    }

    /// <summary>
    /// .NET string'indeki CSV metnini ayrıştırır. String UTF-16 olduğu için önce
    /// UTF-8'e çevrilir (bu bir kopyadır); büyük dosyalarda bayt aşırı yüklemesini tercih edin.
    /// </summary>
    public static RustCsvTablosu CsvOku(string metin, char ayirici = ',')
    {
        ArgumentNullException.ThrowIfNull(metin);
        int enFazlaBayt = Encoding.UTF8.GetMaxByteCount(metin.Length);
        byte[] kiralik = ArrayPool<byte>.Shared.Rent(enFazlaBayt);
        try
        {
            int baytSayisi = Encoding.UTF8.GetBytes(metin, kiralik);
            // Rust tabloyu kendi belleğine kopyalayarak kurduğu için tamponu hemen geri verebiliriz.
            return CsvOku(kiralik.AsSpan(0, baytSayisi), ayirici);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(kiralik);
        }
    }

    /// <summary>
    /// Yalnızca gösterim amaçlı: Rust tarafında bilerek panik oluşturur.
    /// Panik sınırda yakalanır ve <see cref="RustPanikException"/> olarak gelir.
    /// </summary>
    public static void PanikSiniriniDene() => HataCevirici.Denetle(YerelMetotlar.PanikDenemesi());

    internal static byte AyiriciyiDogrula(char ayirici)
    {
        if (ayirici > 127 || ayirici is '\r' or '\n' or '.')
        {
            throw new ArgumentException("Ayırıcı tek baytlık bir ASCII karakter olmalı ve '.', '\\r', '\\n' olamaz.", nameof(ayirici));
        }
        return (byte)ayirici;
    }
}

/// <summary>Rust belleğinde duran CSV tablosu.</summary>
/// <remarks>
/// Sütun adları kurulurken bir kez .NET string'lerine kopyalanır; sayılar ise
/// Rust tarafında kalır ve özet istendiğinde orada hesaplanır.
/// </remarks>
public sealed class RustCsvTablosu : ICsvTablosu
{
    private readonly CsvTabloTutamaci _tutamac;

    internal RustCsvTablosu(CsvTabloTutamaci tutamac)
    {
        _tutamac = tutamac;
        try
        {
            SutunAdlari = SutunAdlariniOku(tutamac);
        }
        catch
        {
            // Kurucu yarıda kalırsa nesne çağırana hiç ulaşmaz; Rust belleğini
            // sonlandırıcıyı beklemeden burada geri veriyoruz.
            tutamac.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SutunAdlari { get; }

    /// <inheritdoc />
    public OlcumOzeti SutunOzeti(int indeks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(indeks);
        int kod = YerelMetotlar.CsvSutunOzeti(_tutamac, (nuint)indeks, out YerelOlcumOzeti sonuc);
        HataCevirici.Denetle(kod);
        return sonuc.DisariAktar();
    }

    /// <inheritdoc />
    public OlcumOzeti SutunOzeti(string ad) => SutunOzeti(SutunArama.IndeksBul(SutunAdlari, ad));

    /// <summary>Rust belleğini hemen geri verir. Birden çok kez çağrılabilir.</summary>
    public void Dispose() => _tutamac.Dispose();

    private static string[] SutunAdlariniOku(CsvTabloTutamaci tutamac)
    {
        HataCevirici.Denetle(YerelMetotlar.CsvSutunSayisi(tutamac, out nuint sayi));
        var adlar = new string[(int)sayi];
        for (int i = 0; i < adlar.Length; i++)
        {
            HataCevirici.Denetle(YerelMetotlar.CsvSutunAdi(tutamac, (nuint)i, out nint hamAd));
            try
            {
                adlar[i] = Marshal.PtrToStringUTF8(hamAd) ?? string.Empty;
            }
            finally
            {
                YerelMetotlar.MetinSerbestBirak(hamAd);
            }
        }
        return adlar;
    }
}
