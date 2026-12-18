# Gera o FixarNoTopo.exe com o compilador que já vem no Windows.
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ `
  /r:System.Windows.Forms.dll "/out:$PSScriptRoot\FixarNoTopo.exe" "$PSScriptRoot\FixarNoTopo.cs"
