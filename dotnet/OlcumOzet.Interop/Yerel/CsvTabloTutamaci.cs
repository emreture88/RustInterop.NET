using Microsoft.Win32.SafeHandles;

namespace OlcumOzet.Yerel;

/// <summary>
/// Rust'ın ayırdığı CSV tablosunun opak tutamacı.
/// </summary>
/// <remarks>
/// <para>
/// Neden çıplak <c>nint</c> değil de <see cref="System.Runtime.InteropServices.SafeHandle"/>?
/// </para>
/// <list type="bullet">
///   <item><c>Dispose</c> unutulursa sonlandırıcı (finalizer) belleği yine de geri verir.</item>
///   <item>Tutamaç iki kez serbest bırakılamaz; ikinci <c>Dispose</c> hiçbir şey yapmaz.</item>
///   <item>Bir yerel çağrı sürerken başka iş parçacığı <c>Dispose</c> ederse, gerçek serbest
///   bırakma çağrı bitene kadar ertelenir (referans sayımı).</item>
///   <item>Kapatılmış tutamaçla yapılan çağrı Rust'a ulaşmadan
///   <see cref="ObjectDisposedException"/> fırlatır; Rust asla serbest bırakılmış belleğe dokunmaz.</item>
/// </list>
/// <para>
/// <c>SafeHandleZeroOrMinusOneIsInvalid</c>: Rust hata durumunda boş işaretçi (0)
/// döndürdüğü için 0 "geçersiz" sayılır ve <see cref="ReleaseHandle"/> hiç çağrılmaz.
/// </para>
/// </remarks>
internal sealed class CsvTabloTutamaci : SafeHandleZeroOrMinusOneIsInvalid
{
    // LibraryImport, `out` SafeHandle parametresi için parametresiz ve public
    // bir kurucu ister; nesneyi kendisi oluşturup işaretçiyi içine yerleştirir.
    public CsvTabloTutamaci() : base(ownsHandle: true)
    {
    }

    protected override bool ReleaseHandle()
    {
        // Burada istisna fırlatılmamalı; sonlandırıcı iş parçacığında çalışabilir.
        // Rust'taki fonksiyon boş işaretçiye karşı güvenli ve panik üretmiyor.
        YerelMetotlar.CsvSerbestBirak(handle);
        return true;
    }
}
