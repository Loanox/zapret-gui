# Zapret GUI - strateji tarama (yönetici PowerShell'de çalıştır)
# Önce programda Kur yapılmış olmalı (winws ve Defender istisnası için).
# Her yöntemi kısa süre dener, sonucu strateji-sonuc.txt dosyasına yazar.
$ErrorActionPreference = 'Continue'
$root  = 'C:\Program Files\ZapretGUI'
$winws = "$root\engine\winws.exe"
$list  = "$root\lists\secili.txt"
$out   = Join-Path $PSScriptRoot '..\strateji-sonuc.txt'
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { Write-Host 'Yonetici olarak calistirin.' -ForegroundColor Red; exit 1 }
if (-not (Test-Path $winws)) { Write-Host 'Once programda Kur yapin.' -ForegroundColor Red; exit 1 }

$sites = 'https://discord.com', 'https://www.wattpad.com', 'https://www.pornhub.com', 'https://www.youtube.com'
$strats = @(
  'multisplit --dpi-desync-split-pos=1'
  'multisplit --dpi-desync-split-pos=1,midsld'
  'multisplit --dpi-desync-split-pos=sniext+1'
  'multisplit --dpi-desync-split-pos=1 --dpi-desync-split-seqovl=681'
  'multisplit --dpi-desync-split-pos=2,sld --dpi-desync-split-seqovl=652'
  'multidisorder --dpi-desync-split-pos=1,midsld'
  'multidisorder --dpi-desync-split-pos=1,sniext+1,host+1,midsld'
  'fake --dpi-desync-fooling=badseq'
  'fake --dpi-desync-fooling=md5sig'
  'fake --dpi-desync-fooling=badsum'
  'fake --dpi-desync-ttl=1'
  'fake --dpi-desync-ttl=2'
  'fake --dpi-desync-ttl=3'
  'fake --dpi-desync-ttl=4'
  'fake --dpi-desync-ttl=6'
  'fake --dpi-desync-ttl=8'
  'fake --dpi-desync-autottl=2'
  'fake --dpi-desync-fooling=badseq --dpi-desync-fake-tls-mod=rnd,dupsid,sni=www.google.com'
  'fake --dpi-desync-fooling=badseq --dpi-desync-repeats=6'
  'fake,multisplit --dpi-desync-split-pos=1 --dpi-desync-fooling=badseq'
  'fake,multisplit --dpi-desync-split-pos=1 --dpi-desync-fooling=md5sig'
  'fake,multisplit --dpi-desync-split-pos=1 --dpi-desync-ttl=3'
  'fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq'
  'fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq,md5sig --dpi-desync-repeats=6'
  'fakedsplit --dpi-desync-split-pos=1 --dpi-desync-fooling=badseq'
  'fakedsplit --dpi-desync-split-pos=1 --dpi-desync-ttl=3'
  'fakeddisorder --dpi-desync-split-pos=1 --dpi-desync-fooling=badseq'
  'hostfakesplit --dpi-desync-fooling=badseq'
  'syndata'
  'syndata,multisplit --dpi-desync-split-pos=1'
)

$svc = Get-Service zapretgui -ErrorAction SilentlyContinue
if ($svc -and $svc.Status -eq 'Running') { Stop-Service zapretgui -Force; Start-Sleep 2 }
Get-Process winws -ErrorAction SilentlyContinue | Stop-Process -Force

function Test-Sites {
  $r = foreach ($u in $sites) {
    $c = & curl.exe -s -o NUL -4 --connect-timeout 4 -m 7 -w '%{http_code}' $u
    if ($c -match '^[23]') { 'OK' } else { '--' }
  }
  ,$r
}

$lines = @("Tarih: $(Get-Date)", "Siteler: $($sites -join ' ')", '')
$base = Test-Sites
$lines += "zapret kapali       : $($base -join ' ')"
Write-Host "zapret kapali: $($base -join ' ')"
$i = 0
foreach ($s in $strats) {
  $i++
  $wargs = "--wf-tcp=443 --filter-tcp=443 --hostlist=`"$list`" --dpi-desync=$s"
  $p = Start-Process -FilePath $winws -ArgumentList $wargs -WindowStyle Hidden -PassThru
  Start-Sleep -Milliseconds 1500
  if ($p.HasExited) { $res = 'BASLAMADI (gecersiz arguman)' }
  else { $res = (Test-Sites) -join ' '; Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
  Start-Sleep -Milliseconds 500
  $line = ('{0,2}. {1} => {2}' -f $i, $s, $res)
  $lines += $line
  Write-Host $line
}
Get-Process winws -ErrorAction SilentlyContinue | Stop-Process -Force
if ($svc) { Start-Service zapretgui -ErrorAction SilentlyContinue }
$lines | Set-Content -Path $out -Encoding UTF8
Write-Host "`nBitti. Sonuc: $out" -ForegroundColor Green
