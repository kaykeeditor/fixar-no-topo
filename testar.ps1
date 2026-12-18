# Testa o executável em pastas temporárias, sem instalar nada.
$raiz = Join-Path $env:TEMP ("fixar-teste-" + [guid]::NewGuid().ToString('N'))
$d = "$raiz\dados"; $app = "$raiz\app"
[void](mkdir $d, $app); Copy-Item "$PSScriptRoot\FixarNoTopo.exe" $app
$exe = "$app\FixarNoTopo.exe"; $script:falhas = 0
function Ok($nome, $cond) { if ($cond) { "OK     $nome" } else { $script:falhas++; "FALHOU $nome" } }
function Exec($op, $p) { (Start-Process $exe "$op `"$p`" --quieto" -Wait -PassThru).ExitCode }
# Processo separado: o Shell guarda nomes em cache por processo.
function Exibido($p) { $env:ALVO = $p; powershell -NoProfile -Command '[Console]::OutputEncoding=[Text.Encoding]::UTF8; $s = New-Object -ComObject Shell.Application; $s.NameSpace((Split-Path $env:ALVO)).ParseName((Split-Path $env:ALVO -Leaf)).Name' }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
function Data($p) { [IO.Directory]::GetLastWriteTimeUtc($p) }
$pin = [string][char]0xA0 + [char]::ConvertFromUtf32(0x1F4CC) + ' '
$velha = [datetime]::new(2020, 5, 4, 3, 2, 0, [DateTimeKind]::Utc)

$a = "$d\Ação & 100% 'x'"; [void](mkdir $a); [IO.Directory]::SetCreationTimeUtc($a, $velha); [IO.Directory]::SetLastWriteTimeUtc($a, $velha)
Ok 'fixar' ((Exec --fixar $a) -eq 0)
Ok 'nome exibido com alfinete' ((Exibido $a) -eq $pin + (Split-Path $a -Leaf))
Ok 'nome real intacto' (Test-Path -LiteralPath $a)
Ok 'datas futuras' ((Data $a).Year -eq 2099 -and [IO.Directory]::GetCreationTimeUtc($a).Year -eq 2099)
Ok 'fixar de novo não estraga' (((Exec --fixar $a) -eq 0) -and @(Get-Content "$app\fixadas.txt").Count -eq 1)
Ok 'desafixar' ((Exec --desafixar $a) -eq 0)
Ok 'datas restauradas' ((Data $a) -eq $velha -and [IO.Directory]::GetCreationTimeUtc($a) -eq $velha)
Ok 'desktop.ini removido' (-not (Test-Path -LiteralPath "$a\desktop.ini"))
Ok 'atributos restaurados' ((Get-Item -LiteralPath $a).Attributes -eq 'Directory')
Ok 'desafixar sem estar fixada dá erro' ((Exec --desafixar $a) -eq 1)
Ok 'recusa pasta do sistema' ((Exec --fixar $env:ProgramData) -eq 1)

# Pasta aberta por outro programa (um terminal trabalhando dentro dela).
$u = "$d\EmUso"; [void](mkdir $u); [IO.Directory]::SetCreationTimeUtc($u, $velha); [IO.Directory]::SetLastWriteTimeUtc($u, $velha)
$preso = Start-Process cmd '/c ping -n 60 127.0.0.1 >nul' -WorkingDirectory $u -WindowStyle Hidden -PassThru; Start-Sleep 1
Ok 'fixar pasta em uso' (((Exec --fixar $u) -eq 0) -and (Data $u).Year -eq 2099)
Ok 'desafixar pasta em uso' (((Exec --desafixar $u) -eq 0) -and (Data $u) -eq $velha -and [IO.Directory]::GetCreationTimeUtc($u) -eq $velha)
taskkill /pid $preso.Id /t /f | Out-Null

$b = "$d\ComIcone"; [void](mkdir $b)
[IO.File]::WriteAllText("$b\desktop.ini", "[.ShellClassInfo]`r`nIconResource=C:\x\é.ico,0`r`n", [Text.Encoding]::Default)
[void](Exec --fixar $b); [void](Exec --desafixar $b)
$t = [IO.File]::ReadAllText("$b\desktop.ini")
Ok 'ícone personalizado preservado' ($t.Contains('IconResource=C:\x\é.ico,0') -and -not $t.Contains('FixarNoTopo'))

1..6 | % { [void](mkdir "$d\m$_") }
$ps = 1..6 | % { Start-Process $exe "--fixar `"$d\m$_`" --quieto" -PassThru }; $ps | Wait-Process
Ok 'várias pastas ao mesmo tempo' (@(Get-Content "$app\fixadas.txt").Count -eq 6)

function Atalho($n) { $l = (New-Object -ComObject WScript.Shell).CreateShortcut("$d\$n.lnk"); $l.TargetPath = $d; $l.Save(); [IO.File]::SetCreationTimeUtc("$d\$n.lnk", $velha); [IO.File]::SetLastWriteTimeUtc("$d\$n.lnk", $velha) }
Atalho 'L1'; Atalho 'L2'
Ok 'fixar atalho' (((Exec --fixar "$d\L1.lnk") -eq 0) -and [IO.File]::GetLastWriteTimeUtc("$d\${pin}L1.lnk").Year -eq 2099)
Ok 'desafixar atalho' (((Exec --desafixar "$d\${pin}L1.lnk") -eq 0) -and [IO.File]::GetLastWriteTimeUtc("$d\L1.lnk") -eq $velha -and [IO.File]::GetCreationTimeUtc("$d\L1.lnk") -eq $velha)
[void](Exec --fixar "$d\L2.lnk")

$v = Start-Process $exe '--vigiar' -PassThru; Start-Sleep 2
Set-Content "$d\m1\novo.txt" 'x'; Start-Sleep 5
Ok 'vigia mantém no topo após mudança' ((Data "$d\m1").Year -eq 2099)
Rename-Item "$d\m2" 'renomeada'; Start-Sleep 5
Ok 'vigia acompanha renomeação' ((Exibido "$d\renomeada") -eq $pin + 'renomeada')
[void](Exec --desafixar "$d\m1")
Ok 'desafixar usa a data real mais recente' ([math]::Abs(((Data "$d\m1") - [datetime]::UtcNow).TotalMinutes) -lt 1)
function Renomear($de, $para) { (New-Object -ComObject Shell.Application).NameSpace($d).ParseName($de).Name = $para; Start-Sleep 5 }
Renomear 'm3' 'PeloExplorer'
Ok 'F2 no Explorer renomeia de verdade' ((Test-Path "$d\PeloExplorer") -and -not (Test-Path "$d\m3") -and (Exibido "$d\PeloExplorer") -eq $pin + 'PeloExplorer')
Renomear 'm4' ($pin + 'Com Pin')
Ok 'F2 mantendo o alfinete no texto' ((Test-Path "$d\Com Pin") -and (Exibido "$d\Com Pin") -eq $pin + 'Com Pin')
Renomear 'm5' 'm6'
Ok 'F2 para nome já usado vira "(2)"' ((Test-Path "$d\m6 (2)") -and (Test-Path "$d\m6") -and (Exibido "$d\m6 (2)") -eq $pin + 'm6 (2)')
Rename-Item "$d\${pin}L2.lnk" 'L3.lnk'; Start-Sleep 5
Ok 'vigia acompanha atalho renomeado' (((Exec --desafixar "$d\${pin}L3.lnk") -eq 0) -and [IO.File]::GetLastWriteTimeUtc("$d\L3.lnk") -eq $velha -and [IO.File]::GetCreationTimeUtc("$d\L3.lnk") -eq $velha)
Ok 'desafixar depois do F2' (((Exec --desafixar "$d\PeloExplorer") -eq 0) -and (Exibido "$d\PeloExplorer") -eq 'PeloExplorer')
$v.Refresh(); $cpu = $v.TotalProcessorTime.TotalSeconds
"       vigia: {0:N0} MB, {1:N2}s de CPU" -f ($v.PrivateMemorySize64 / 1MB), $cpu
Stop-Process -Id $v.Id; $v.WaitForExit()
Remove-Item $raiz -Recurse -Force
if ($script:falhas) { "$($script:falhas) teste(s) falharam"; exit 1 } else { 'Todos os testes passaram' }
