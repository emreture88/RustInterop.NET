# RustInterop.NET

Rust'ta yazılmış bir kütüphaneyi .NET 8'den güvenli biçimde çağırmanın çalışan bir örneği.

[Rust ile saha verisi](https://www.emreture.com/blog/rust-ile-saha-verisi-modbus-ve-sabit-bellek.html) yazısında .NET ile birlikte kullanmaktan kısaca bahsetmiştim. Bu repo o kısmın kodu: küçük ama gerçekçi bir iş (ölçüm dizilerini özetlemek), C arayüzü, bellek sahipliği, hata kodları, panik sınırı ve hepsinin arkasına saklandığı sade bir C# API'si. Aynı işin saf C# sürümü de var; testler iki sürümün aynı sonucu verdiğini doğruluyor, benchmark ise hangisinin ne kadar hızlı olduğunu ölçüyor.

## İçindekiler

- [Ne yapıyor](#ne-yapıyor)
- [Hızlı başlangıç (Docker)](#hızlı-başlangıç-docker)
- [Proje yapısı](#proje-yapısı)
- [Rust köprüsü ne zaman mantıklı, ne zaman değil](#rust-köprüsü-ne-zaman-mantıklı-ne-zaman-değil)
- [C arayüzü](#c-arayüzü)
- [Bellek sahipliği kuralları](#bellek-sahipliği-kuralları)
- [Hatalar ve panik](#hatalar-ve-panik)
- [.NET tarafı](#net-tarafı)
- [Benchmark sonuçları](#benchmark-sonuçları)
- [Platform notları](#platform-notları)
- [Docker olmadan kurulum](#docker-olmadan-kurulum)

## Ne yapıyor

`olcum_ozet` kütüphanesi bir `double` dizisi alır ve şunları hesaplar:

- adet, ortalama, en küçük, en büyük
- örneklem standart sapması (Welford yöntemiyle, tek geçişte)
- p50, p90, p95, p99 yüzdelikleri (doğrusal ara değerleme, Excel'deki `YÜZDEBİRLİK.DHL` ile aynı tanım)

Ayrıca başlık satırı olan bir CSV metnini sütunlara ayırıp her sütunu ayrı özetleyebilir. Noktalı virgül ayırıcı ve ondalık virgül (Türkçe Excel çıktısı) desteklenir, Türkçe karakterli sütun adları UTF-8 olarak gidip gelir.

C# tarafından kullanımı:

```csharp
double[] basinclar = SensordenOku();
OlcumOzeti ozet = RustOzetleyici.Ozetle(basinclar);   // dizi kopyalanmaz
Console.WriteLine($"ort={ozet.Ortalama} p99={ozet.P99}");

using RustCsvTablosu tablo = RustOzetleyici.CsvOku(File.ReadAllBytes("olcumler.csv"), ';');
OlcumOzeti sicaklik = tablo.SutunOzeti("sıcaklık_°C");
```

Çağıran taraf hiç işaretçi, hata kodu ya da serbest bırakma fonksiyonu görmez.

## Hızlı başlangıç (Docker)

Makinede yalnızca Docker olması yeterli. Rust ve .NET 8 SDK imajların içinde.

```bash
git clone https://github.com/emreture88/RustInterop.NET.git
```

```bash
cd RustInterop.NET
```

```bash
docker compose build
```

Örnek uygulama:

```bash
docker compose run --rm ornek
```

Rust testleri (`cargo test`):

```bash
docker compose run --rm rust-test
```

.NET testleri (xUnit):

```bash
docker compose run --rm test
```

Benchmark (birkaç dakika sürer, makinede başka yük yokken çalıştırın):

```bash
docker compose run --rm benchmark
```

Benchmark çıktıları `benchmark-sonuclari/` klasörüne yazılır. Yalnızca bir grubu çalıştırmak için filtre verilebilir:

```bash
docker compose run --rm benchmark --filter '*Csv*'
```

İşiniz bitince imajları silmek için:

```bash
docker compose --profile araclar down --rmi all
```

Dockerfile iki aşamalı: ilk aşama `rust:1-slim-bookworm` içinde kütüphaneyi derler, ikinci aşama `mcr.microsoft.com/dotnet/sdk:8.0` içinde .NET çözümünü derler ve ilk aşamadan yalnızca `libolcum_ozet.so` dosyasını alır. Rust araç zinciri son imaja girmez.

## Proje yapısı

```
rust/olcum_ozet/
  src/ozet.rs            Welford, yüzdelikler, OlcumOzeti yapısı (unsafe yok)
  src/csv.rs             CSV ayrıştırıcı (unsafe yok)
  src/hata.rs            Hata tipi ve C'ye giden sayısal kodlar
  src/ffi.rs             C arayüzü; projedeki bütün unsafe kod burada
  tests/c_arayuzu.rs     C arayüzünü ham işaretçilerle çağıran testler

dotnet/
  OlcumOzet.Interop/
    Yerel/               LibraryImport tanımları, SafeHandle, hata çevirici
    RustOzetleyici.cs    Dışarıya açılan C# API'si
    Yonetilen/           Aynı işin saf C# sürümü (karşılaştırma için)
  OlcumOzet.Ornek/       Konsol örneği
  OlcumOzet.Tests/       xUnit testleri, iki uygulamanın eşdeğerlik testleri dahil
  OlcumOzet.Benchmark/   BenchmarkDotNet karşılaştırması
```

Rust tarafında hesap yapan kod ile C sınırını yöneten kod bilerek ayrı. `ozet.rs` ve `csv.rs` sıradan Rust kodu; `&[f64]`, `&str` ve `Result` ile çalışıyor. `ffi.rs` ise yalnızca çeviri yapıyor: işaretçiyi doğrula, dilime çevir, saf katmanı çağır, sonucu yaz, hata kodunu döndür. `unsafe` kodu tek dosyada toplamak gözden geçirilecek yüzeyi küçültüyor.

## Rust köprüsü ne zaman mantıklı, ne zaman değil

Önce kısa cevap: çoğu iş için değil. Modern .NET hızlı; `Span<T>`, SIMD, `ArrayPool` ve iyi bir JIT ile C# kodu çoğu hesaplamada Rust'a yakın çalışır. Bu repodaki benchmark'ta da küçük dizilerde iki taraf başa baş çıktı; fark ancak iş büyüdüğünde açılıyor (aşağıya bakın). Bir yerel kütüphane eklemek ise derleme hattına ikinci bir araç zinciri, her platform için ayrı ikili dosya ve `unsafe` bir sınır ekler.

Mantıklı olduğu durumlar:

- **Zaten Rust'ta yazılmış, test edilmiş bir kod varsa.** Örneğin sahada çalışan bir Rust servisinin ayrıştırma veya hesap modülünü masaüstü .NET uygulamasında da kullanmak. İki ayrı uygulamayı senkron tutmak yerine tek kaynak.
- **Bellek kullanımının öngörülebilir olması gerekiyorsa.** Rust tarafında GC yok; büyük ara yapılar (burada CSV tablosu) .NET yığınına hiç girmez ve GC duraklamalarına katkı yapmaz.
- **Rust ekosisteminde .NET'te karşılığı olmayan ya da çok daha olgun bir kütüphane varsa** (bazı sıkıştırma, kriptografi, ayrıştırma veya geometri kütüphaneleri gibi).
- **Aynı kütüphaneyi .NET dışında da (Python, Go, C, mobil) kullanacaksanız.** C arayüzü herkesin konuşabildiği ortak dil.
- **Ölçtünüz ve gerçekten fark var.** Tahmine göre değil, kendi verinizle yapılmış benchmark'a göre.

Mantıksız olduğu durumlar:

- **Çok sayıda küçük çağrı.** Her çağrının sabit bir maliyeti var. Birkaç düzine elemanlık dizileri saniyede binlerce kez göndermek, kazandığınızdan fazlasını sınırda kaybettirebilir. Sınırı az sayıda, büyük işle geçin.
- **Sınırdan geçen veri dönüşüm gerektiriyorsa.** .NET string'i UTF-16, Rust'ınki UTF-8. Her çağrıda metni dönüştürmek, karmaşık nesne ağaçlarını taşımak hızı yer.
- **Ekip Rust bilmiyorsa.** `unsafe` sınırdaki bir hata .NET'in hiçbir güvenlik ağının yakalayamayacağı bir bellek bozulmasına dönüşebilir.
- **Darboğaz başka yerdeyse.** Veritabanı, ağ veya disk beklerken hesaplamayı hızlandırmak bir şey değiştirmez.

## C arayüzü

Rust'ın kendi ABI'si kararlı değil; .NET ile konuşmanın yolu C ABI'si. Bunun için üç şey gerekiyor:

**1. `#[unsafe(no_mangle)] extern "C"`**: Fonksiyon adı derleyici tarafından değiştirilmesin ve C çağrı kuralı kullanılsın.

```rust
#[unsafe(no_mangle)]
pub unsafe extern "C" fn olcum_ozet_hesapla(
    veri: *const f64,
    uzunluk: usize,
    sonuc: *mut OlcumOzeti,
) -> i32
```

(Rust 2024 sürümünde `no_mangle` özniteliği `unsafe(...)` içine yazılıyor; çünkü aynı adı taşıyan iki sembol bağlayıcıda tanımsız davranışa yol açabilir.)

**2. `#[repr(C)]` yapı**: Alanlar yazıldığı sırayla ve C hizalamasıyla dizilir. .NET'teki `[StructLayout(LayoutKind.Sequential)]` yapı bunun birebir eşi. Yapı yalnızca `u64` ve `f64` içerdiği için iki tarafta da "blittable": hiç dönüştürülmeden, bayt bayt kopyalanarak geçer. Boyutu iki tarafta da test ediliyor (72 bayt).

**3. Sonuç değil hata kodu döndürmek**: `Result` sınırı geçemez. Her fonksiyon `i32` döndürür (0 başarı), asıl sonuç çağıranın verdiği çıktı işaretçisine yazılır.

Fonksiyonların tam listesi:

| Fonksiyon | Ne yapar |
|---|---|
| `olcum_ozet_hesapla(veri, uzunluk, *sonuc)` | Dizinin özetini çıkarır |
| `olcum_csv_ayristir(metin, uzunluk, ayirici, **tablo)` | UTF-8 CSV'yi ayrıştırır, opak tablo tutamacı verir |
| `olcum_csv_sutun_sayisi(tablo, *sayi)` | Sütun sayısı |
| `olcum_csv_sutun_adi(tablo, indeks, **ad)` | Sütun adı (Rust'ın ayırdığı metin) |
| `olcum_csv_sutun_ozeti(tablo, indeks, *sonuc)` | Bir sütunun özeti |
| `olcum_csv_serbest_birak(tablo)` | Tabloyu serbest bırakır |
| `olcum_son_hata_mesaji()` | Bu iş parçacığındaki son hatanın açıklaması |
| `olcum_metin_serbest_birak(metin)` | Rust'ın verdiği metni serbest bırakır |
| `olcum_surum()` | Sürüm metni (statik, serbest bırakılmaz) |
| `olcum_panik_denemesi()` | Bilerek panik üretir; yalnızca gösterim ve test için |

## Bellek sahipliği kuralları

Sınırın iki tarafında iki ayrı bellek yöneticisi var: .NET'in GC'si ve Rust'ın ayırıcısı. Kural basit: **belleği kim ayırdıysa o serbest bırakır.**

| Bellek | Sahibi | Ömrü | Kim serbest bırakır |
|---|---|---|---|
| Ölçüm dizisi, CSV baytları | .NET | Çağrı süresince sabitlenir (`fixed`) | .NET (GC) |
| `OlcumOzeti` sonucu | .NET (yığında) | Rust yalnızca içine yazar | Gerekmez |
| CSV tablosu | Rust (`Box`) | `Dispose` edilene kadar | Rust, `olcum_csv_serbest_birak` ile |
| Hata mesajı, sütun adı | Rust (`CString`) | .NET kopyalayana kadar | Rust, `olcum_metin_serbest_birak` ile |
| Sürüm metni | Rust (statik) | Program boyunca | Hiç kimse |

Bunun pratikteki anlamı:

- Rust, .NET'in verdiği diziyi **ödünç alır**. Çağrı süresince okur, işaretçiyi saklamaz. .NET tarafındaki `fixed` bloğu bittiğinde GC diziyi taşıyabilir; Rust o adrese bir daha dokunmamalıdır.
- Rust'ın verdiği belleği .NET'in `Marshal.FreeHGlobal`'ı veya C'nin `free`'si ile bırakmak tanımsız davranıştır. Ayırıcılar farklı; sonuç bir çökme de olabilir, fark edilmeyen bir bellek bozulması da. Her ayırma için Rust'ta bir `*_serbest_birak` fonksiyonu var.
- Rust tarafında sahiplik devri `Box::into_raw` ve `CString::into_raw` ile yapılıyor; bunlar Rust'a "bunu artık sen bırakma" der. Geri alma `Box::from_raw` ve `CString::from_raw` ile.
- .NET tarafında tablo tutamacı `SafeHandle` içinde tutuluyor. Bu sayede `Dispose` unutulsa da sonlandırıcı belleği geri verir, iki kez serbest bırakma olmaz ve kapatılmış tutamaçla yapılan çağrı Rust'a hiç ulaşmadan `ObjectDisposedException` fırlatır.

## Hatalar ve panik

Her fonksiyon bir hata kodu döndürür; açıklama ise ayrıca `olcum_son_hata_mesaji` ile alınır. Son hata Rust'ta `thread_local!` içinde tutulur (C'deki `errno` gibi), böylece aynı anda hata alan iki .NET iş parçacığının mesajları karışmaz. Testlerde 64 paralel görevle bu doğrulanıyor.

.NET tarafı kodları şu istisnalara çevirir:

| Kod | Anlamı | .NET istisnası |
|---|---|---|
| 1 | Geçersiz argüman (boş işaretçi vb.) | `ArgumentException` |
| 2 | Boş girdi | `ArgumentException` |
| 3 | NaN veya sonsuz değer | `ArgumentException` |
| 4 | Geçersiz UTF-8 | `ArgumentException` |
| 5 | CSV biçim hatası | `FormatException` |
| 6 | Olmayan sütun | `ArgumentOutOfRangeException` |
| 99 | Rust'ta panik | `RustPanikException` |

Saf C# sürümü aynı girdilere aynı istisna tiplerini fırlatır; bu da testlerde kontrol ediliyor.

**Panik neden ayrı bir konu?** Rust 1.81'den beri `extern "C"` bir fonksiyondan dışarı taşan panik süreci doğrudan sonlandırır. .NET uygulamanız hiçbir istisna görmez, `finally` blokları çalışmaz, loglar yazılmaz; süreç kapanır. Bu yüzden C arayüzündeki her fonksiyonun gövdesi `std::panic::catch_unwind` içinde çalışıyor ve panik `99` koduna çevriliyor. Örnek uygulamanın son adımı bunu gösteriyor: Rust'ta bilerek sınır dışı indeksleme yapılıyor, .NET tarafına `RustPanikException` geliyor ve sonraki çağrı normal çalışıyor. Rust'ın varsayılan panik kancası mesajı standart hata akışına da yazar; konsolda gördüğünüz `thread '<unnamed>' panicked at ...` satırı oradan geliyor.

`Cargo.toml` içinde `panic = "unwind"` açıkça yazılı. `panic = "abort"` seçilirse `catch_unwind` hiçbir şey yakalayamaz.

## .NET tarafı

**`LibraryImport`**: Eski `DllImport`'un kaynak üreticili hali. Sıralama (marshalling) kodu derleme anında C# olarak üretiliyor; çalışma anında yansıma yok, Native AOT ile uyumlu. Kütüphane adı uzantısız yazılıyor (`"olcum_ozet"`), .NET platforma göre doğru dosyayı arıyor.

```csharp
[LibraryImport("olcum_ozet", EntryPoint = "olcum_ozet_hesapla")]
internal static partial int OzetHesapla(double* veri, nuint uzunluk, out YerelOlcumOzeti sonuc);
```

Rust'taki `usize` için `nuint` kullanılıyor; 64 bit sistemde ikisi de 8 bayt.

**Kopyasız dizi geçirme**: `ReadOnlySpan<double>` `fixed` ile sabitleniyor ve adresi doğrudan Rust'a veriliyor. Dizi, dizinin bir dilimi (`AsSpan(1000, 5000)`), `stackalloc` veya yerel bellek fark etmiyor; hepsi aynı yoldan geçiyor ve hiçbiri kopyalanmıyor.

```csharp
fixed (double* ilkEleman = olcumler)
{
    int kod = YerelMetotlar.OzetHesapla(ilkEleman, (nuint)olcumler.Length, out var sonuc);
    HataCevirici.Denetle(kod);
    return sonuc.DisariAktar();
}
```

**Metinler**: CSV için bayt aşırı yüklemesi (`ReadOnlySpan<byte>`) var; dosyadan okunan UTF-8 baytlar olduğu gibi Rust'a gider. `string` aşırı yüklemesi ise önce UTF-16'dan UTF-8'e çevirir (`ArrayPool`'dan kiralanan bir tamponla). Rust'tan gelen metinler `Marshal.PtrToStringUTF8` ile kopyalanır ve hemen Rust'a geri verilir.

**`SafeHandle`**: `CsvTabloTutamaci`, `SafeHandleZeroOrMinusOneIsInvalid`'dan türüyor. `LibraryImport` `out CsvTabloTutamaci` parametresini kendisi yönetiyor: çağrıdan önce boş tutamacı oluşturuyor, Rust'ın yazdığı işaretçiyi içine yerleştiriyor. Bir yerel çağrı sürerken başka bir iş parçacığı `Dispose` ederse, asıl serbest bırakma çağrı bitene kadar erteleniyor.

## Benchmark sonuçları

Aşağıdaki sayılar bu repodaki Dockerfile ile kurulan imajda yapılan tek bir ölçümün sonucu; kendi makinenizde farklı çıkacaktır. Kendiniz ölçmek için `docker compose run --rm benchmark`.

**Ölçüm ortamı**

- Apple M2, macOS üzerinde Docker Desktop (Linux sanal makinesi: 8 çekirdek, yaklaşık 4 GB bellek)
- Konteyner: Debian 12 (bookworm), arm64
- .NET SDK 8.0.428, çalışma zamanı .NET 8.0.34, Arm64 RyuJIT AdvSIMD
- Rust 1.100.1, `--release`, `lto = true`, `codegen-units = 1`
- BenchmarkDotNet 0.14.0, varsayılan iş (DefaultJob)
- Ölçüm sırasında Docker'da başka bir projenin 4 küçük konteyneri çalışıyordu (ölçümden hemen sonra bakıldığında toplam yaklaşık yüzde 3 işlemci, 160 MB bellek); macOS tarafındaki diğer uygulamalar da açıktı. Hiçbir konteynerin çalışmadığı önceki bir denemede süreler en fazla yüzde 9 farklı çıkmış, oranlar ve aşağıdaki yorumlar değişmemişti.

**Dizi özeti** (Welford + sıralı kopya + 4 yüzdelik)

| Yöntem | Eleman | Ortalama süre | Hata payı | Oran | .NET tarafında ayrılan |
|---|---:|---:|---:|---:|---:|
| C# | 16 | 128,6 ns | 1,06 ns | 1,00 | 152 B |
| Rust | 16 | 126,7 ns | 2,48 ns | 0,99 | 0 B |
| C# | 1.000 | 11.464 ns | 198 ns | 1,00 | 8.024 B |
| Rust | 1.000 | 12.328 ns | 189 ns | 1,08 | 0 B |
| C# | 1.000.000 | 73,21 ms | 0,36 ms | 1,00 | 8.000.318 B |
| Rust | 1.000.000 | 20,82 ms | 0,41 ms | 0,28 | 23 B |

**CSV** (100.000 satır, 3 sütun, `;` ayırıcı ve ondalık virgül, UTF-8 baytlarından ayrıştırma + her sütunun özeti)

| Yöntem | Ortalama süre | Hata payı | Oran | .NET tarafında ayrılan |
|---|---:|---:|---:|---:|
| C# | 30,04 ms | 0,44 ms | 1,00 | 8.693.844 B |
| Rust | 12,20 ms | 0,14 ms | 0,41 | 255 B |

**Nasıl okumalı**

- **Küçük dizilerde fark yok.** 16 elemanda ikisi neredeyse aynı, 1.000 elemanda C# yüzde 8 kadar önde. Bu boyutlarda sınırı geçmenin sabit maliyeti, Rust'ın kazandırdığı süreyi yiyor. Rust'ı küçük ve sık çağrılar için kullanmanın anlamı yok.
- **Bir milyon elemanda Rust yaklaşık 3,5 kat hızlı.** Bu işte zamanın büyük kısmının sıralamaya gittiğini düşünüyorum (Rust'ın `sort_unstable_by` ile .NET'in `Array.Sort`'u farklı algoritmalar), ama bunu ayrıca ölçmedim. Yani bu sonuç "Rust her işte 3,5 kat hızlı" demek değil; "bu işte, bu sıralama ile" demek.
- **CSV'de Rust yaklaşık 2,5 kat hızlı.** C# tarafı her sütun için bir `List<double>` büyütüyor ve bu, Gen2 dahil çöp toplama tetikliyor (tabloda Gen0, Gen1 ve Gen2 sütunları dolu). Rust tarafında tablo yerel bellekte durduğu için .NET GC'si hiç çalışmıyor.
- **"Ayrılan" sütunu yalnızca .NET yığınını sayar.** Rust da kendi belleğini ayırıyor (sıralı kopya, CSV tablosu); BenchmarkDotNet bunu göremez. Rust tarafındaki 0 B "hiç bellek kullanmadı" değil, "GC'ye yük bindirmedi" demek.
- C# sürümü bilinçli olarak sıradan, özenli bir C# kodu; ayrıca optimize edilmedi (ör. sıralama yerine seçme algoritması, `List` yerine önceden boyutlanmış dizi). Daha çok emek verilmiş bir C# sürümü aradaki farkı daraltabilir; bunu denemedim.

Ham çıktılar `benchmark-sonuclari/results/` altına yazılıyor (repoya eklenmedi).

## Platform notları

Rust `cdylib` çıktısının adı platforma göre değişir; .NET de aynı kurala göre arar:

| Platform | Rust çıktısı | .NET'in aradığı ad |
|---|---|---|
| Linux | `target/release/libolcum_ozet.so` | `libolcum_ozet.so` |
| macOS | `target/release/libolcum_ozet.dylib` | `libolcum_ozet.dylib` |
| Windows | `target\release\olcum_ozet.dll` | `olcum_ozet.dll` |

`OlcumOzet.Interop.csproj`, hangisi varsa onu çıktı klasörüne kopyalar; bu projeye başvuran her proje (örnek, testler, benchmark) dosyayı kendiliğinden alır. Dosya bulunamazsa derleme bir uyarı verir; çalışma anındaki hata ise `DllNotFoundException` olur.

Dikkat edilecekler:

- **Mimari aynı olmalı.** arm64 bir .NET süreci x64 bir `.so` yükleyemez (Apple Silicon'da Rosetta ile çalışan x64 .NET de arm64 `.dylib` yükleyemez). Gerekirse hedefi açıkça verin: `cargo build --release --target x86_64-unknown-linux-gnu`.
- **Linux'ta glibc sürümü.** `.so` derlendiği sistemin glibc sürümüne bağlıdır. Yeni bir dağıtımda derlenen dosya eski bir dağıtımda `GLIBC_2.xx not found` hatası verebilir. Bu repoyu hazırlarken tam olarak buna denk geldim: `rust:1-slim` imajı artık Debian 13 (glibc 2.41), .NET 8 SDK imajı ise Debian 12 (glibc 2.36) tabanlı. Bu kütüphane yeni sembollere ihtiyaç duymadığı için yine de çalıştı, ama bu şansa bağlı. Dockerfile bu yüzden Rust aşamasında `rust:1-slim-bookworm` kullanıyor; iki aşama da aynı glibc ile çalışıyor. Alpine (musl) kullanacaksanız Rust'ı da `x86_64-unknown-linux-musl` / `aarch64-unknown-linux-musl` hedefiyle derleyin.
- **macOS'ta imzalama ve karantina.** İnternetten indirilen `.dylib` Gatekeeper tarafından engellenebilir; kendi derlediğiniz dosyada sorun olmaz.
- **Windows'ta** Rust'ın MSVC araç zinciri (`x86_64-pc-windows-msvc`) önerilir. DLL'in yanında ek bir çalışma zamanı dosyası gerekmez.
- **NuGet paketi** yapacaksanız yerel dosyalar `runtimes/linux-x64/native/`, `runtimes/osx-arm64/native/`, `runtimes/win-x64/native/` gibi klasörlere konur; .NET doğru olanı kendisi seçer.
- `NativeLibrary.SetDllImportResolver` ile dosyayı özel bir yerden yüklemek de mümkün; bu örnekte gerek olmadı.

## Docker olmadan kurulum

Gerekenler: Rust araç zinciri (rustup ile, 1.85 veya üstü; `edition = "2024"` kullanılıyor) ve .NET 8 SDK.

1. Rust kütüphanesini derleyin ve testlerini çalıştırın:

```bash
cd rust/olcum_ozet
```

```bash
cargo test --release
```

```bash
cargo build --release
```

2. Kök klasöre dönüp .NET çözümünü derleyin. Interop projesi `rust/olcum_ozet/target/release/` altındaki kütüphaneyi kendiliğinden bulur:

```bash
cd ../..
```

```bash
dotnet build RustInterop.sln -c Release
```

3. Testler, örnek ve benchmark:

```bash
dotnet test RustInterop.sln -c Release
```

```bash
dotnet run --project dotnet/OlcumOzet.Ornek -c Release
```

```bash
dotnet run --project dotnet/OlcumOzet.Benchmark -c Release -- --filter '*'
```

Rust kütüphanesini değiştirdikten sonra .NET tarafını yeniden derlemeyi unutmayın; yeni `.so` / `.dylib` / `.dll` ancak o zaman çıktı klasörüne kopyalanır.

## Lisans

MIT
