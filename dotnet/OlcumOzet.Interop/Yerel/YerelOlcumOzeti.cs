using System.Runtime.InteropServices;

namespace OlcumOzet.Yerel;

/// <summary>
/// Rust'taki <c>#[repr(C)] struct OlcumOzeti</c>'nin bellek düzeni olarak birebir eşi.
/// </summary>
/// <remarks>
/// Alan sırası, tipleri ve sayısı Rust tarafıyla aynı olmak zorunda. Yapı yalnızca
/// <c>ulong</c> ve <c>double</c> içerdiği için "blittable"dır: .NET onu dönüştürmeden,
/// Rust'ın yazdığı baytları olduğu gibi okur. Boyut 72 bayttır; testlerde ve Rust
/// tarafında ayrıca kontrol ediliyor.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct YerelOlcumOzeti
{
    public ulong Adet;
    public double Ortalama;
    public double EnKucuk;
    public double EnBuyuk;
    public double StandartSapma;
    public double P50;
    public double P90;
    public double P95;
    public double P99;

    public readonly OlcumOzeti DisariAktar() =>
        new((long)Adet, Ortalama, EnKucuk, EnBuyuk, StandartSapma, P50, P90, P95, P99);
}
