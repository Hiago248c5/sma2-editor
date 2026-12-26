@echo off
rem Usa o compilador C# que ja vem no Windows. Nao precisa instalar nada.
cd /d "%~dp0"
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -nologo -target:winexe -optimize+ -platform:x64 -codepage:65001 -resource:idiomas\textos.tsv,textos.tsv -win32icon:src\icone.ico -out:Sma2Editor.exe src\*.cs
