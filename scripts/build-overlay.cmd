@echo off
setlocal

set "ROOT=%~dp0.."
set "SRC=%ROOT%\media\overlay\whale-overlay.cs"
set "OUT=%ROOT%\media\overlay\whale-overlay.exe"

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo [build-overlay] csc.exe not found 1>&2
  exit /b 1
)

"%FW%\csc.exe" /nologo /unsafe /target:winexe /platform:anycpu /optimize+ "/out:%OUT%" "/reference:%FW%\System.Windows.Forms.dll" "/reference:%FW%\System.Drawing.dll" "/reference:%FW%\System.Web.Extensions.dll" "%SRC%"

exit /b %errorlevel%
