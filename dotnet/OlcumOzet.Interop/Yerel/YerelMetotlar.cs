using System.Runtime.InteropServices;

namespace OlcumOzet.Yerel;

/// <summary>
/// Rust kütüphanesindeki <c>extern "C"</c> fonksiyonların birebir karşılıkları.
/// </summary>
/// <remarks>
/// <para>
/// <c>LibraryImport</c>, eski <c>DllImport</c>'un kaynak üreticili (source generator)
/// halidir. Sıralama (marshalling) kodu çalışma anında yansıma ile değil, derleme
/// anında C# olarak üretilir. Sonuç: başlangıçta ek maliyet yok, AOT ile uyumlu ve
/// üretilen kodu IDE'de açıp okuyabilirsiniz (Dependencies > Analyzers >
/// Microsoft.Interop.LibraryImportGenerator).
/// </para>
/// <para>
/// Kütüphane adı uzantısız ve öneksiz yazılır. .NET platforma göre
/// <c>libolcum_ozet.so</c>, <c>libolcum_ozet.dylib</c> veya <c>olcum_ozet.dll</c>
/// dosyasını uygulama klasöründe arar.
/// </para>
/// <para>
/// Bu sınıf bilerek <c>internal</c>: ham işaretçiler ve hata kodları dışarıya
/// sızmasın, herkes <see cref="RustOzetleyici"/> üzerinden çalışsın.
/// </para>
/// </remarks>
internal static unsafe partial class YerelMetotlar
{
    private const string Kutuphane = "olcum_ozet";

    // Rust: fn olcum_ozet_hesapla(veri: *const f64, uzunluk: usize, sonuc: *mut OlcumOzeti) -> i32
    // usize -> nuint: işaretçi genişliğinde işaretsiz tamsayı (64 bit sistemde 8 bayt).
    [LibraryImport(Kutuphane, EntryPoint = "olcum_ozet_hesapla")]
    internal static partial int OzetHesapla(double* veri, nuint uzunluk, out YerelOlcumOzeti sonuc);

    // `out CsvTabloTutamaci`: üretilen kod önce boş bir SafeHandle oluşturur, Rust'ın
    // yazdığı işaretçiyi ona yerleştirir. Böylece çağrı ile SafeHandle'a atama arasında
    // bir istisna olsa bile tutamaç kaybolmaz (sızıntı yok).
    [LibraryImport(Kutuphane, EntryPoint = "olcum_csv_ayristir")]
    internal static partial int CsvAyristir(byte* metin, nuint uzunluk, byte ayirici, out CsvTabloTutamaci tablo);

    // SafeHandle parametre olarak geçerken çağrı süresince referans sayacı artırılır.
    // Başka bir iş parçacığı o sırada Dispose etse bile Rust tablosu çağrı bitene kadar yaşar.
    [LibraryImport(Kutuphane, EntryPoint = "olcum_csv_sutun_sayisi")]
    internal static partial int CsvSutunSayisi(CsvTabloTutamaci tablo, out nuint sayi);

    // Dönen metin Rust'ın belleğindedir; MetinSerbestBirak ile geri verilmelidir.
    [LibraryImport(Kutuphane, EntryPoint = "olcum_csv_sutun_adi")]
    internal static partial int CsvSutunAdi(CsvTabloTutamaci tablo, nuint indeks, out nint ad);

    [LibraryImport(Kutuphane, EntryPoint = "olcum_csv_sutun_ozeti")]
    internal static partial int CsvSutunOzeti(CsvTabloTutamaci tablo, nuint indeks, out YerelOlcumOzeti sonuc);

    // Yalnızca CsvTabloTutamaci.ReleaseHandle çağırır. Ham nint alıyor, çünkü
    // ReleaseHandle içinde SafeHandle'ın kendisini yeniden sıralamak anlamsız olur.
    [LibraryImport(Kutuphane, EntryPoint = "olcum_csv_serbest_birak")]
    internal static partial void CsvSerbestBirak(nint tablo);

    [LibraryImport(Kutuphane, EntryPoint = "olcum_son_hata_mesaji")]
    internal static partial nint SonHataMesaji();

    [LibraryImport(Kutuphane, EntryPoint = "olcum_metin_serbest_birak")]
    internal static partial void MetinSerbestBirak(nint metin);

    // Statik metin: serbest BIRAKILMAZ.
    [LibraryImport(Kutuphane, EntryPoint = "olcum_surum")]
    internal static partial nint Surum();

    [LibraryImport(Kutuphane, EntryPoint = "olcum_panik_denemesi")]
    internal static partial int PanikDenemesi();
}
