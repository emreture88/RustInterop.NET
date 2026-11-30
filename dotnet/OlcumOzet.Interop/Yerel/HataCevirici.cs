using System.Runtime.InteropServices;

namespace OlcumOzet.Yerel;

/// <summary>
/// Rust'ın döndürdüğü sayısal hata kodlarını .NET istisnalarına çevirir.
/// </summary>
internal static class HataCevirici
{
    /// <summary>Kod 0 değilse uygun istisnayı fırlatır.</summary>
    public static void Denetle(int kod)
    {
        if (kod == (int)OlcumHataKodu.Basarili)
        {
            return;
        }

        // Mesajı hemen, aynı iş parçacığında okuyoruz. Rust tarafında son hata
        // iş parçacığına özel (thread_local) tutulduğu için araya başka bir
        // iş parçacığının çağrısı giremez.
        string mesaj = SonHataMesajiniAl() ?? $"Rust kütüphanesi {kod} hata kodu döndürdü.";

        throw (OlcumHataKodu)kod switch
        {
            OlcumHataKodu.GecersizArguman => new ArgumentException(mesaj),
            OlcumHataKodu.BosGirdi => new ArgumentException(mesaj),
            OlcumHataKodu.GecersizDeger => new ArgumentException(mesaj),
            OlcumHataKodu.GecersizUtf8 => new ArgumentException(mesaj),
            OlcumHataKodu.CsvBicimHatasi => new FormatException(mesaj),
            OlcumHataKodu.SutunBulunamadi => new ArgumentOutOfRangeException(paramName: "indeks", message: mesaj),
            OlcumHataKodu.Panik => new RustPanikException(mesaj),
            _ => new InvalidOperationException($"Bilinmeyen hata kodu {kod}: {mesaj}"),
        };
    }

    /// <summary>
    /// Rust'ın ayırdığı hata metnini .NET string'ine kopyalar ve Rust belleğini geri verir.
    /// </summary>
    private static string? SonHataMesajiniAl()
    {
        nint hamMetin = YerelMetotlar.SonHataMesaji();
        if (hamMetin == 0)
        {
            return null;
        }

        try
        {
            // UTF-8 baytlarını NUL'a kadar okuyup UTF-16 .NET string'ine dönüştürür (kopya).
            return Marshal.PtrToStringUTF8(hamMetin);
        }
        finally
        {
            // Kopyayı aldık; asıl bellek Rust'ın, yine Rust bırakmalı.
            YerelMetotlar.MetinSerbestBirak(hamMetin);
        }
    }
}
