@echo off
cd /d "%~dp0"
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -nologo -optimize+ -platform:x64 -codepage:65001 -resource:idiomas\textos.tsv,textos.tsv -out:testes\Testes.exe testes\Testes.cs src\Lang.cs src\Tools.cs src\Names.cs src\Gba.cs src\Level.cs src\LevelView.cs src\SpriteView.cs src\Transplant.cs src\SnesCode.cs src\SnesPrints.cs || exit /b 1
testes\Testes.exe %*
