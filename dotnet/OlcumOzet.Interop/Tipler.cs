namespace OlcumOzet;

/// <summary>Bir ölçüm dizisinin özeti.</summary>
/// <param name="Adet">Özetlenen değer sayısı.</param>
/// <param name="Ortalama">Aritmetik ortalama.</param>
/// <param name="EnKucuk">En küçük değer.</param>
/// <param name="EnBuyuk">En büyük değer.</param>
/// <param name="StandartSapma">Örneklem standart sapması (n - 1). Tek değerde 0.</param>
/// <param name="P50">Medyan.</param>
/// <param name="P90">90. yüzdelik.</param>
/// <param name="P95">95. yüzdelik.</param>
/// <param name="P99">99. yüzdelik.</param>
public readonly record struct OlcumOzeti(
    long Adet,
    double Ortalama,
    double EnKucuk,
    double EnBuyuk,
    double StandartSapma,
    double P50,
    double P90,
    double P95,
    double P99);

/// <summary>
/// Rust kütüphanesinin hata kodları. Sayılar Rust'taki <c>hata.rs</c> sabitleriyle aynıdır.
/// </summary>
public enum OlcumHataKodu
{
    Basarili = 0,
    GecersizArguman = 1,
    BosGirdi = 2,
    GecersizDeger = 3,
    GecersizUtf8 = 4,
    CsvBicimHatasi = 5,
    SutunBulunamadi = 6,
    Panik = 99,
}

/// <summary>
/// Rust tarafında beklenmeyen bir panik oluştu ve C sınırında yakalandı.
/// </summary>
/// <remarks>
/// Bu bir hata (bug) işaretidir; girdi doğrulamasından kaynaklanan durumlar
/// için değil. Süreç ayakta kalır ve sonraki çağrılar normal çalışır.
/// </remarks>
public sealed class RustPanikException(string mesaj) : Exception(mesaj);

/// <summary>Sütunları ayrı ayrı özetlenebilen CSV tablosu.</summary>
public interface ICsvTablosu : IDisposable
{
    /// <summary>Başlık satırındaki sütun adları.</summary>
    IReadOnlyList<string> SutunAdlari { get; }

    /// <summary>Sütunun özetini verir. Sütun boşsa <see cref="ArgumentException"/>.</summary>
    OlcumOzeti SutunOzeti(int indeks);

    /// <summary>Adıyla bulunan ilk sütunun özetini verir. Yoksa <see cref="KeyNotFoundException"/>.</summary>
    OlcumOzeti SutunOzeti(string ad);
}

internal static class SutunArama
{
    public static int IndeksBul(IReadOnlyList<string> adlar, string ad)
    {
        for (int i = 0; i < adlar.Count; i++)
        {
            if (string.Equals(adlar[i], ad, StringComparison.Ordinal))
            {
                return i;
            }
        }
        throw new KeyNotFoundException($"'{ad}' adında bir sütun yok.");
    }
}
