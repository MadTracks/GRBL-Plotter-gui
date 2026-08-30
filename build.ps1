<#
    GRBL-Plotter derleme + test betiği.

    Neden iki adım: ana proje eski tarz csproj (packages.config, WinForms .resx) ve
    yalnızca Visual Studio'nun full MSBuild'i ile derleniyor. Test projesi SDK tarzı,
    'dotnet' ile derleniyor. Betik sıralamayı garanti eder ki testler bayat bir
    binary'ye karşı çalışmasın.

    Kullanım:
      .\build.ps1                # ana proje + testler
      .\build.ps1 -UpdateGolden  # golden dosyaları yeniden üret
      .\build.ps1 -SkipTests     # yalnız ana proje
#>
param(
    [switch]$UpdateGolden,
    [switch]$SkipTests,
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

Write-Host "==> Building main project ($Configuration)" -ForegroundColor Cyan
& $msbuild "$root\GRBL-Plotter.sln" -p:Configuration=$Configuration -p:Platform="Any CPU" -v:minimal -nologo -m
if ($LASTEXITCODE -ne 0) { throw "Ana proje derlemesi başarısız." }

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
