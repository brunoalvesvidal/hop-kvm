@echo off
rem Compila a Ponte de Perifericos com o compilador C# que ja vem no Windows (.NET Framework 4).
rem Saida: bin\Ponte.exe
setlocal
cd /d "%~dp0"
if not exist bin mkdir bin
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /out:bin\Ponte.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  src\*.cs
if errorlevel 1 (
  echo.
  echo FALHA NA COMPILACAO
  exit /b 1
)
echo Compilado: bin\Ponte.exe
