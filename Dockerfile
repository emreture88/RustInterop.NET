# syntax=docker/dockerfile:1

# ---------------------------------------------------------------------------
# 1. aşama: Rust kütüphanesini derle
# ---------------------------------------------------------------------------
# .so dosyası derlendiği glibc sürümüne ve işlemci mimarisine bağlıdır. Bu yüzden
# Rust imajını .NET 8 imajıyla aynı Debian sürümüne (12, bookworm) sabitliyoruz.
# Düz `rust:1-slim` artık Debian 13 tabanlı; orada derlenen bir .so, daha eski
# glibc'li bir sistemde "GLIBC_2.xx not found" hatası verebilir.
FROM rust:1-slim-bookworm AS rust-derleme

WORKDIR /src/rust/olcum_ozet
COPY rust/olcum_ozet/ ./

# Kütüphaneyi derle ve test ikililerini de hazırla; `docker compose run rust-test`
# testleri yeniden derlemeden çalıştırsın.
RUN cargo build --release \
 && cargo test --release --no-run

# ---------------------------------------------------------------------------
# 2. aşama: .NET çözümünü derle, Rust kütüphanesini yanına koy
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS uygulama

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1

WORKDIR /src

# Önce yalnızca proje dosyaları: kaynak kod değişince NuGet paketleri yeniden indirilmesin.
COPY RustInterop.sln ./
COPY dotnet/Directory.Build.props dotnet/
COPY dotnet/OlcumOzet.Interop/OlcumOzet.Interop.csproj dotnet/OlcumOzet.Interop/
COPY dotnet/OlcumOzet.Ornek/OlcumOzet.Ornek.csproj dotnet/OlcumOzet.Ornek/
COPY dotnet/OlcumOzet.Tests/OlcumOzet.Tests.csproj dotnet/OlcumOzet.Tests/
COPY dotnet/OlcumOzet.Benchmark/OlcumOzet.Benchmark.csproj dotnet/OlcumOzet.Benchmark/
RUN dotnet restore RustInterop.sln

COPY dotnet/ dotnet/

# Rust aşamasından yalnızca derlenmiş kütüphaneyi alıyoruz; Rust araç zinciri
# bu imaja girmiyor. Interop projesi dosyayı bu yolda arıyor.
COPY --from=rust-derleme /src/rust/olcum_ozet/target/release/libolcum_ozet.so rust/olcum_ozet/target/release/

RUN dotnet build RustInterop.sln -c Release --no-restore

CMD ["dotnet", "run", "--project", "dotnet/OlcumOzet.Ornek", "-c", "Release", "--no-build"]
