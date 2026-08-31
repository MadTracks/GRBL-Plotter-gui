<#
    GRBL-Plotter derleme + test betiği.

    Neden iki adım: ana proje eski tarz csproj (packages.config, WinForms .resx) ve
    yalnızca Visual Studio'nun full MSBuild'i ile derleniyor. Test projesi SDK tarzı,
    'dotnet' ile derleniyor. Betik sıralamayı garanti eder ki testler bayat bir
    binary'ye karşı çalışmasın.

    Kullanım:
      .\build.ps1                 # ana proje + testler
      .\build.ps1 -UpdateGolden   # golden dosyaları yeniden üret
      .\build.ps1 -SkipTests      # yalnız ana proje
      .\build.ps1 -ShowWarnings   # elenen kod analizi uyarılarını da göster
#>
param(
    [switch]$UpdateGolden,
    [switch]$SkipTests,
    [switch]$ShowWarnings,
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw "vswhere.exe bulunamadı - Visual Studio kurulu mu?" }

$vsPath = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -property installationPath
if (-not $vsPath) { throw "MSBuild içeren bir Visual Studio kurulumu bulunamadı." }

$msbuild = Join-Path $vsPath "MSBuild\Current\Bin\MSBuild.exe"
if (-not (Test-Path $msbuild)) { throw "MSBuild.exe bulunamadı: $msbuild" }

# packages/ git'te yok sayiliyor, yani temiz bir klonda paketler eksik olur.
# packages.config tarzi projeler icin restore ayri bir cagri: -t:restore tek basina
# yalnizca PackageReference'i geri yukluyor.
Write-Host "==> Restoring packages" -ForegroundColor Cyan
& $msbuild "$root\GRBL-Plotter.sln" -t:restore -p:RestorePackagesConfig=true -v:quiet -nologo
if ($LASTEXITCODE -ne 0) { throw "Paket geri yukleme basarisiz." }

# Upstream'de RunCodeAnalysis=true ve FxCop analizorleri (3.3.2) acik: tam bir
# derleme ~615 CA uyarisi basiyor, hepsi mevcut kodda. O duvarin icinde YENI bir
# uyari gorunmuyor - bu yuzden CA uyarilari varsayilan olarak eleniyor.
# Derleyici uyarilari (CS) ve butun hatalar HER ZAMAN gosteriliyor.
Write-Host "==> Building main project ($Configuration)" -ForegroundColor Cyan
$buildOutput = & $msbuild "$root\GRBL-Plotter.sln" -p:Configuration=$Configuration -p:Platform="Any CPU" -v:minimal -nologo -m 2>&1
$buildFailed = $LASTEXITCODE -ne 0
# Upstream'de RunCodeAnalysis=true ve FxCop analizorleri (3.3.2) acik: tam bir
# derleme ~615 CA uyarisi basiyor, hepsi mevcut kodda. O duvarin icinde YENI bir
# uyari gorunmuyor - bu yuzden CA uyarilari eleniyor.
#
# Derleyici uyarilari (CS) ve butun hatalar HER ZAMAN gosteriliyor. Bir ara
# "uyari sayisini bir temelle karsilastir" denedim; artimli derleme daha az
# uyari bastigi icin temel anlamsizlasiyor ve yeni bir uyari temelin altinda
# gizlenebiliyordu - yani tam da onlemek istedigim sey.
if ($ShowWarnings) {
    $buildOutput | Write-Host
}
else {
    $buildOutput | Where-Object { $_ -notmatch 'warning CA[0-9]' } | Write-Host
    $hidden = @($buildOutput | Where-Object { $_ -match 'warning CA[0-9]' }).Count
    if ($hidden -gt 0) {
        Write-Host "    ($hidden kod analizi uyarisi elendi - hepsi icin: -ShowWarnings)" -ForegroundColor DarkGray
    }
}

if ($buildFailed) { throw "Ana proje derlemesi başarısız." }

if ($SkipTests) { Write-Host "Tests skipped." -ForegroundColor Yellow; exit 0 }

Write-Host "==> Building and running tests" -ForegroundColor Cyan
if ($UpdateGolden) {
    $env:GRBLPLOTTER_UPDATE_GOLDEN = "1"
    Write-Host "    (regenerating golden files)" -ForegroundColor Yellow
} else {
    Remove-Item Env:\GRBLPLOTTER_UPDATE_GOLDEN -ErrorAction SilentlyContinue
}

& dotnet test "$root\GRBL-Plotter.Tests\GRBL-Plotter.Tests.csproj" -c $Configuration --nologo
exit $LASTEXITCODE
