# Kovan C# surumunu derler: bin\Kovan.exe
# Ek kurulum gerekmez: Windows'ta hazir gelen .NET Framework 4.x derleyicisi (csc.exe, C# 5) kullanilir.
# Kullanim:  powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path "$fw\csc.exe")) { $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }   # 32 bit Windows
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'
$out = Join-Path $here 'bin'
if (-not (Test-Path $out)) { New-Item -ItemType Directory $out | Out-Null }

$refs = @(
  "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$fw\System.Xaml.dll",
  "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll", "$fw\System.Web.Extensions.dll", "$fw\System.Security.dll",
  "$fw\System.Management.dll", "$fw\System.Core.dll", "$fw\Microsoft.CSharp.dll",
  "$wpf\UIAutomationClient.dll", "$wpf\UIAutomationTypes.dll",
  # Windows Runtime (calan medya, Bluetooth, etkin nokta): .winmd dosyalari Windows'ta hazir gelir
  "$fw\System.Runtime.dll", "$fw\System.Runtime.InteropServices.WindowsRuntime.dll", "$fw\System.Runtime.WindowsRuntime.dll",
  "$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd",
  "$env:WINDIR\System32\WinMetadata\Windows.Media.winmd", "$env:WINDIR\System32\WinMetadata\Windows.Storage.winmd",
  # Bluetooth / radyolar ve mobil etkin nokta
  "$env:WINDIR\System32\WinMetadata\Windows.Devices.winmd", "$env:WINDIR\System32\WinMetadata\Windows.Networking.winmd",
  # bildirimler paneli (Windows bildirimlerini okuma / silme)
  "$env:WINDIR\System32\WinMetadata\Windows.UI.winmd", "$env:WINDIR\System32\WinMetadata\Windows.ApplicationModel.winmd"
)
$src = Get-ChildItem (Join-Path $here 'src') -Filter *.cs -Recurse | ForEach-Object { $_.FullName }
# buyuk XAML'ler (Ayarlar penceresi) ayri dosyada durur ve exe'nin icine gomulur
$res = Get-ChildItem (Join-Path $here 'src') -Filter *.xaml | ForEach-Object { "/resource:$($_.FullName),Kovan.$($_.Name)" }
$cargs = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', "/out:$out\Kovan.exe") + ($refs | ForEach-Object { "/r:$_" }) + $res + $src
$sw = [Diagnostics.Stopwatch]::StartNew()
& $csc @cargs
if ($LASTEXITCODE -ne 0) { Write-Host "DERLEME HATASI" -ForegroundColor Red; exit 1 }
Write-Host ("Derlendi: bin\Kovan.exe ({0} ms)" -f $sw.ElapsedMilliseconds) -ForegroundColor Green
