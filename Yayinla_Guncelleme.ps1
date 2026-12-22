param(
    [Parameter(Mandatory=$true)]
    [string]$Version,
    [string]$Notes = "Yeni ozellikler, performans iyilestirmeleri ve hata duzeltmeleri."
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$cleanVer = $Version.Trim().TrimStart('v','V')
$tag = "v$cleanVer"

Write-Host "=== MEHNEX FPS BOOST CENTER $tag YAYINLAMA SIHIRBAZI ===" -ForegroundColor Cyan

# 1) Update version numbers across AssemblyInfo.cs, KontrolPanel.iss, and AutoUpdater.cs
$asmFile = Join-Path $root 'src\AssemblyInfo.cs'
(Get-Content -LiteralPath $asmFile -Raw) `
  -replace 'AssemblyVersion\("[^"]+"\)', "AssemblyVersion(`"$cleanVer.0`")" `
  -replace 'AssemblyFileVersion\("[^"]+"\)', "AssemblyFileVersion(`"$cleanVer.0`")" |
  Set-Content -LiteralPath $asmFile -Encoding UTF8

$issFile = Join-Path $root 'installer\KontrolPanel.iss'
$issContent = (Get-Content -LiteralPath $issFile -Raw -Encoding UTF8) `
  -replace 'AppVersion=.*', "AppVersion=$cleanVer" `
  -replace 'AppVerName=.*', "AppVerName=Mehnex FPS Boost Center $cleanVer" `
  -replace 'VersionInfoVersion=.*', "VersionInfoVersion=$cleanVer.0"
[System.IO.File]::WriteAllText($issFile, $issContent, (New-Object System.Text.UTF8Encoding($true)))

$updFile = Join-Path $root 'src\AutoUpdater.cs'
(Get-Content -LiteralPath $updFile -Raw -Encoding UTF8) `
  -replace 'public const string CurrentVersion = "[^"]+";', "public const string CurrentVersion = `"$cleanVer`";" |
  Set-Content -LiteralPath $updFile -Encoding UTF8

# 2) Build EXE + Setup
& (Join-Path $root 'build.ps1')

$setupPath = Join-Path $root 'dist\Mehnex_FPS_Boost_Center_Setup.exe'
$exePath   = Join-Path $root 'dist\MehnexFPSBoostCenter.exe'
if (-not (Test-Path -LiteralPath $setupPath)) { throw "Setup bulunamadi: $setupPath" }

# SHA-256 & VirusTotal baglantilarini otomatik ekle
$shaSetup = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$shaExe   = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
$vtBlock  = "`n`n---`n### 🛡️ Güvenlik Doğrulaması (VirusTotal & SHA-256)`n| Dosya | SHA-256 | VirusTotal |`n|---|---|---|`n| **``Mehnex_FPS_Boost_Center_Setup.exe``** | ``$shaSetup`` | [🔍 VirusTotal'da Gör](https://www.virustotal.com/gui/file/$shaSetup) |`n| **``MehnexFPSBoostCenter.exe``** | ``$shaExe`` | [🔍 VirusTotal'da Gör](https://www.virustotal.com/gui/file/$shaExe) |"
$FullNotes = $Notes + $vtBlock

# 3) Publish to GitHub Releases (so ALL installed PCs immediately see 1-click update!)
$gh = @('C:\Program Files\GitHub CLI\gh.exe', "$env:LOCALAPPDATA\Programs\GitHub CLI\gh.exe") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $gh) { $cmd = Get-Command gh -ErrorAction SilentlyContinue; if ($cmd) { $gh = $cmd.Source } }
if ($gh) {
    Write-Host "GitHub Release ($tag) olusturuluyor ve Mehnex_FPS_Boost_Center_Setup.exe yukleniyor..." -ForegroundColor Green
    & $gh release create $tag $setupPath --repo mehnes29/Mehnex-FPS-Boost-Center --title "Mehnex FPS Boost Center $tag" --notes $FullNotes
    Write-Host "TAMAMLANDI! Kurulu olan tum bilgisayarlar simdi $tag guncellemesini tek tikla alabilir." -ForegroundColor Green
} else {
    Write-Host ""
    Write-Host "Derleme bitti: $setupPath" -ForegroundColor Green
    Write-Host "Not: GitHub CLI (gh) kurulu degil. GitHub reponda 'Releases -> Draft a new release' acip:" -ForegroundColor Yellow
    Write-Host "  1) Tag: $tag" -ForegroundColor White
    Write-Host "  2) Dosya olarak '$setupPath' yukle ve 'Publish release' tikla!" -ForegroundColor White
    Write-Host "  3) Kurulu tum PC'lerde Kontrol Panel otomatik 'Guncelleme Var ($tag)' butonu gosterecek." -ForegroundColor White
}
