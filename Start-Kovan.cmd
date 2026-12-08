@echo off
rem Kovan'i baslatir. Normalde Start-Kovan.vbs kullanilir (cokerse yeniden baslatir).
rem Bu dosya, VBScript'in yuklu olmadigi bilgisayarlar icin yedektir. bin\Kovan.exe yoksa once derler.
where wscript.exe >nul 2>nul && if exist "%WINDIR%\System32\vbscript.dll" (
  start "" wscript.exe "%~dp0Start-Kovan.vbs"
  exit /b
)
if not exist "%~dp0bin\Kovan.exe" powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if not exist "%~dp0bin\Kovan.exe" (
  echo Kovan derlenemedi. Yukaridaki hatalara bakin.
  pause
  exit /b 1
)
start "" "%~dp0bin\Kovan.exe"