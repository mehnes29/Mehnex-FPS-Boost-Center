$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'

Write-Host '[1/3] MehnexFPSBoostCenter.exe derleniyor (x64)...' -ForegroundColor Cyan
$sources = Get-ChildItem (Join-Path $root 'src\*.cs') | Select-Object -ExpandProperty FullName

& $csc /nologo /utf8output /codepage:65001 /platform:x64 /target:winexe /optimize+ `
  /win32icon:"$root\config\app.ico" `
  /win32manifest:"$root\config\app.manifest" `
  /out:"$dist\MehnexFPSBoostCenter.exe" `
  /r:"$wpf\PresentationFramework.dll" `
  /r:"$wpf\PresentationCore.dll" `
  /r:"$wpf\WindowsBase.dll" `
  /r:System.Xaml.dll `
  /r:System.Windows.Forms.dll `
  /r:System.Drawing.dll `
  /r:System.Management.dll `
  /r:System.ServiceProcess.dll `
  /r:Microsoft.CSharp.dll `
  /r:"$root\libs\LibreHardwareMonitorLib.dll" `
  /r:"$root\libs\RAMSPDToolkit-NDD.dll" `
  /r:"$root\libs\HidSharp.dll" `
  $sources

if ($LASTEXITCODE -ne 0) { throw "Derleme basarisiz (EXIT=$LASTEXITCODE)" }

Write-Host '[2/3] Config, ikon ve DLL dosyalari dist/ icine kopyalaniyor...' -ForegroundColor Cyan
Copy-Item -Force "$root\config\MehnexFPSBoostCenter.exe.config" "$dist\"
Copy-Item -Force "$root\config\app.ico" "$dist\"
if (Test-Path -LiteralPath "$root\config\update_repo.txt") { Copy-Item -Force "$root\config\update_repo.txt" "$dist\" }
Copy-Item -Force "$root\libs\*.dll" "$dist\"

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe', 'C:\Program Files\Inno Setup 6\ISCC.exe') | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
    Write-Host '[3/3] Inno Setup ile Mehnex_FPS_Boost_Center_Setup.exe paketleniyor...' -ForegroundColor Cyan
    & $iscc "$root\installer\KontrolPanel.iss"
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup basarisiz (EXIT=$LASTEXITCODE)" }
    Write-Host "TAMAMLANDI! -> $dist\Mehnex_FPS_Boost_Center_Setup.exe" -ForegroundColor Green
} else {
    Write-Host "TAMAMLANDI! -> $dist\MehnexFPSBoostCenter.exe (Kurulum paketi icin Inno Setup 6 kurabilirsin)" -ForegroundColor Green
}
