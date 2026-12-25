@echo off
rem Uses the C# compiler that comes with Windows. Optional argument: path of the exe to create.
cd /d "%~dp0"
set OUT=%~1
if "%OUT%"=="" set OUT=DS4 Windows More Better.exe
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set WINMD=%WINDIR%\System32\WinMetadata
"%NET%\csc.exe" /nologo /codepage:65001 /platform:x64 /target:winexe /optimize+ /win32manifest:src\app.manifest /win32icon:src\ui\app.ico /lib:"%NET%\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:UIAutomationTypes.dll /r:System.Web.Extensions.dll /r:System.ServiceProcess.dll /r:System.IO.Compression.dll /r:"%NET%\System.Runtime.dll" /r:"%NET%\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"%WINMD%\Windows.Gaming.winmd" /r:"%WINMD%\Windows.Foundation.winmd" /r:"%WINMD%\Windows.System.winmd" /r:"%WINMD%\Windows.Devices.winmd" /resource:src\ui\Theme.xaml,Theme.xaml /resource:src\ui\Main.xaml,Main.xaml /resource:src\ui\Editor.xaml,Editor.xaml /resource:src\ui\Stick.xaml,Stick.xaml /resource:src\ui\Trigger.xaml,Trigger.xaml /resource:src\ui\Motion.xaml,Motion.xaml /resource:src\ui\Drift.xaml,Drift.xaml /resource:src\ui\OverEdit.xaml,OverEdit.xaml /resource:src\ui\xbox.pad,xbox.pad /resource:src\ui\ps5.pad,ps5.pad /resource:src\ui\joycons.pad,joycons.pad /resource:src\ui\joyleft.pad,joyleft.pad /resource:src\ui\joyright.pad,joyright.pad /resource:src\fr.txt,fr.txt /resource:src\es.txt,es.txt /resource:src\de.txt,de.txt /resource:src\it.txt,it.txt /resource:src\pt.txt,pt.txt /resource:src\ui\app.ico,app.ico "/out:%OUT%" src\*.cs
