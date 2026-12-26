@echo off
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" "%~dp0Twigline.csproj" /nologo /v:minimal /clp:ErrorsOnly /p:Configuration=Release
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo Ready: %~dp0bin\Twigline.exe
