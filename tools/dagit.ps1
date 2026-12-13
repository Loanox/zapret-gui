# Zapret GUI - dağıtım paketi: tek dosyalık self-contained exe + KULLANIM.txt -> ZapretGUI-<sürüm>.zip
# Yalnızca derler ve paketler; sisteme dokunmaz, hiçbir şey indirmez (NuGet paketleri zaten kullanımda).
$ErrorActionPreference = 'Stop'
$root    = Resolve-Path (Join-Path $PSScriptRoot '..')
$csproj  = Join-Path $root 'src\ZapretGui.App\ZapretGui.App.csproj'
$full    = ([xml](Get-Content $csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $full) { throw 'csproj içinde Version bulunamadı.' }
$version = ($full -split '\.')[0..1] -join '.'   # 0.2.0 -> 0.2
$dagitim = Join-Path $root 'dagitim'
$out     = Join-Path $dagitim 'out'
$zip     = Join-Path $dagitim "ZapretGUI-$version.zip"
$sha     = Join-Path $dagitim "ZapretGUI-$version.sha256.txt"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Remove-Item $zip, $sha -ErrorAction SilentlyContinue

& dotnet publish (Join-Path $root 'src\ZapretGui.App') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $out
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish başarısız.' }

$exe = Join-Path $out 'ZapretGui.App.exe'
if (-not (Test-Path $exe)) { throw "Exe bulunamadı: $exe" }

$stage = Join-Path $dagitim 'zip-hazirlik'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory $stage | Out-Null
Copy-Item $exe (Join-Path $stage 'ZapretGUI.exe')
Copy-Item (Join-Path $dagitim 'KULLANIM.txt') $stage
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
Remove-Item $stage -Recurse -Force

$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path $zip -Leaf)" | Set-Content -Path $sha -Encoding ASCII

'{0}  ({1:N1} MB)' -f $zip, ((Get-Item $zip).Length / 1MB)
"exe: {0:N1} MB" -f ((Get-Item $exe).Length / 1MB)
"SHA256: $hash"
