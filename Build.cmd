@echo off
setlocal
cd /d "%~dp0Source"
set "fx=%SystemRoot%\Microsoft.NET\FrameworkArm64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "win=%SystemRoot%\System32\WinMetadata"
set "output=..\Daylight.exe"
if /I "%~1"=="test" set "output=..\Daylight-test.exe"
set "opts=/target:winexe /win32icon:Daylight.ico /out:%output% /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"%win%\Windows.Media.winmd" /r:"%win%\Windows.ApplicationModel.winmd" /r:"%win%\Windows.UI.winmd" Alerts.cs AudioBattery.cs JblBattery.cs Compact.cs Desktop.cs Dashboard.cs Demo.cs Cards.cs Services.cs"
"%fx%\csc.exe" /nologo /nowarn:0649 /codepage:65001 /optimize+ /platform:anycpu /r:"%fx%\System.Runtime.dll" /r:"%fx%\System.Threading.Tasks.dll" /r:"%fx%\System.Collections.dll" /r:"%fx%\WPF\PresentationFramework.dll" /r:"%fx%\WPF\PresentationCore.dll" /r:"%fx%\WPF\WindowsBase.dll" /r:"%fx%\System.Xaml.dll" /r:"%fx%\System.Runtime.WindowsRuntime.dll" /r:"%fx%\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"%win%\Windows.Foundation.winmd" /r:"%win%\Windows.Devices.winmd" /r:"%win%\Windows.Storage.winmd" %opts% PowerSource.cs DeviceBattery.cs
if errorlevel 1 exit /b 1
if /I "%~1"=="test" (
    start "" /wait "..\Daylight-test.exe" --test
    if errorlevel 1 exit /b 1
    echo All tests passed. Sample screenshots are in .\test-output.
)
exit /b 0



