# Teste automatizado local: servidor + cliente simulado na mesma maquina.
# O cliente (simular=1) nao injeta nada, apenas registra o que receberia.
param([string]$Exe = "$PSScriptRoot\..\bin\Ponte.exe", [string]$Dir = "$env:TEMP\ponte_teste")

$ErrorActionPreference = 'Stop'
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class T {
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] struct MI { public int dx, dy; public uint data, flags, time; public IntPtr ex; }
  [StructLayout(LayoutKind.Sequential)] struct KI { public ushort vk, scan; public uint flags, time; public IntPtr ex; }
  [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MI mi; [FieldOffset(0)] public KI ki; }
  [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
  [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int sz);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  static void S(INPUT i) { SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))); }
  public static void Init() { SetProcessDPIAware(); }
  public static void Move(int dx, int dy) { var i = new INPUT(); i.u.mi.dx = dx; i.u.mi.dy = dy; i.u.mi.flags = 1; S(i); }
  public static void Btn(uint f) { var i = new INPUT(); i.u.mi.flags = f; S(i); }
  public static void Wheel(int d) { var i = new INPUT(); i.u.mi.flags = 0x800; i.u.mi.data = unchecked((uint)d); S(i); }
  public static void Key(ushort vk, bool up) { var i = new INPUT(); i.type = 1; i.u.ki.vk = vk; i.u.ki.flags = up ? 2u : 0u; S(i); }
  public static string Pos() { POINT p; GetCursorPos(out p); return p.X + "," + p.Y; }
}
"@
[T]::Init()
# Area de trabalho virtual (todos os monitores), igual ao que o Ponte.exe usa
$vsL = [T]::GetSystemMetrics(76); $vsT = [T]::GetSystemMetrics(77); $vsW = [T]::GetSystemMetrics(78); $vsH = [T]::GetSystemMetrics(79)
$edgeX = $vsL + $vsW - 3                                   # perto da borda direita
$centro = "$($vsL + [int][Math]::Floor($vsW / 2)),$($vsT + [int][Math]::Floor($vsH / 2))"
function Y($frac) { return $vsT + [int]($vsH * $frac) }

$falhas = 0
function Check($nome, $cond) {
  if ($cond) { Write-Output "  OK    $nome" } else { Write-Output "  FALHA $nome"; $script:falhas++ }
}
function Wait-Log($file, $pattern, $ms = 4000) {
  $sw = [Diagnostics.Stopwatch]::StartNew()
  while ($sw.ElapsedMilliseconds -lt $ms) {
    if ((Test-Path $file) -and (Select-String -Path $file -Pattern $pattern -Quiet)) { return $true }
    Start-Sleep -Milliseconds 100
  }
  return $false
}

Get-Process Ponte -ErrorAction SilentlyContinue | Stop-Process -Force
if (Test-Path $Dir) { Get-ChildItem $Dir | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue }
New-Item -ItemType Directory $Dir -Force | Out-Null
$sLog = "$Dir\server.log"; $cLog = "$Dir\client.log"; $noIni = "ini=$Dir\nao_existe.ini"
$orig = [T]::Pos()

$srv = Start-Process $Exe -PassThru -ArgumentList "modo=servidor", "senha=teste1234", "lado=direita", "porta=24890", "teste=1", "log=$sLog", $noIni
$cli = Start-Process $Exe -PassThru -ArgumentList "modo=cliente", "senha=teste1234", "host=127.0.0.1", "porta=24890", "simular=1", "audio=0", "log=$cLog", $noIni
try {
  Write-Output "1) Conexao e autenticacao"
  Check "cliente conectou" (Wait-Log $cLog "Conectado ao PC")
  Check "servidor viu o cliente" (Wait-Log $sLog "Cliente conectado")

  Write-Output "2) Mouse atravessa a borda direita"
  [void][T]::SetCursorPos($edgeX, (Y 0.46)); Start-Sleep -Milliseconds 100
  [T]::Move(30, 0)
  Check "servidor passou o controle" (Wait-Log $sLog "controle passou para o cliente")
  Check "cliente recebeu ENTER" (Wait-Log $cLog "ENTER lado=Direita")
  Start-Sleep -Milliseconds 200
  $p = [T]::Pos()
  Check "cursor do PC preso no centro ($p)" ($p -eq $centro)
  if ($p -ne $centro) { throw "Cursor nao foi capturado; abortando para nao clicar na tela" }

  Write-Output "3) Movimento, cliques, roda e teclado sao repassados"
  1..3 | ForEach-Object { [T]::Move(15, 7); Start-Sleep -Milliseconds 30 }
  [T]::Btn(0x2); [T]::Btn(0x4)          # clique esquerdo
  [T]::Wheel(120)
  [T]::Key(0x7C, $false); [T]::Key(0x7C, $true)   # F13
  [T]::Key(0xA0, $false); [T]::Key(0x7D, $false); [T]::Key(0x7D, $true); [T]::Key(0xA0, $true)  # Shift+F14
  Check "cliente recebeu movimento" (Wait-Log $cLog "MOVE d=")
  Check "cliente recebeu clique" (Wait-Log $cLog "BUTTON 0 up")
  Check "cliente recebeu roda" (Wait-Log $cLog "WHEEL 120")
  Check "cliente recebeu F13" (Wait-Log $cLog "KEY vk=0x7C .* up")
  Check "cliente recebeu Shift+F14" (Wait-Log $cLog "KEY vk=0x7D .* down")
  Check "cursor do PC continua no centro" ([T]::Pos() -eq $centro)

  Write-Output "4) Voltar pela borda esquerda do cliente"
  [T]::Move(-200, 0)
  Check "cliente enviou LEAVE" (Wait-Log $cLog "LEAVE")
  Check "servidor retomou o controle" (Wait-Log $sLog "controle voltou ao PC em")
  Start-Sleep -Milliseconds 100
  $p = [T]::Pos(); $x = [int]$p.Split(',')[0]
  Check "cursor reapareceu na borda direita ($p)" ($x -ge $vsL + $vsW - 20)

  Write-Output "5) Atalho Ctrl+Alt+P"
  Start-Sleep -Milliseconds 400
  [void][T]::SetCursorPos($edgeX, (Y 0.28)); Start-Sleep -Milliseconds 100; [T]::Move(30, 0)
  Start-Sleep -Milliseconds 300; Check "entrou de novo" ((Select-String -Path $sLog -Pattern "controle passou para o cliente").Count -ge 2)
  [T]::Key(0xA2, $false); [T]::Key(0xA4, $false); [T]::Key(0x50, $false)
  Check "atalho devolveu o controle" (Wait-Log $sLog "Atalho Ctrl\+Alt\+P")
  Check "cliente soltou Ctrl e Alt" (Wait-Log $cLog "RELEASEALL teclas=2")
  [T]::Key(0x50, $true); [T]::Key(0xA4, $true); [T]::Key(0xA2, $true)

  Write-Output "6) Vigia reinstala os hooks se o Windows desliga-los"
  Start-Sleep -Milliseconds 400
  [void][T]::SetCursorPos($edgeX, (Y 0.37)); Start-Sleep -Milliseconds 100; [T]::Move(30, 0)
  Start-Sleep -Milliseconds 300; Check "entrou de novo" ((Select-String -Path $sLog -Pattern "controle passou para o cliente").Count -ge 3)
  [T]::Key(0x87, $false)                 # F24 (so no teste): remove os hooks em silencio, como o Windows faz
  Check "hooks removidos de proposito" (Wait-Log $sLog "Teste: hooks removidos")
  $nMoves = (Select-String -Path $cLog -Pattern "MOVE d=").Count
  1..30 | ForEach-Object { [T]::Move(3, 0); Start-Sleep -Milliseconds 100 }
  Check "vigia detectou e reinstalou" (Wait-Log $sLog "Hooks reinstalados" 6000)
  Start-Sleep -Milliseconds 300
  1..3 | ForEach-Object { [T]::Move(5, 0); Start-Sleep -Milliseconds 50 }
  Start-Sleep -Milliseconds 300
  Check "mouse voltou a ser repassado ao cliente" ((Select-String -Path $cLog -Pattern "MOVE d=").Count -gt $nMoves)
  [T]::Move(-300, 0)
  Start-Sleep -Milliseconds 800; Check "voltou ao PC pela borda" ((Select-String -Path $sLog -Pattern "controle voltou ao PC em").Count -ge 3)
  Write-Output "7) Queda da conexao devolve o mouse ao PC"
  Start-Sleep -Milliseconds 400
  [void][T]::SetCursorPos($edgeX, (Y 0.65)); Start-Sleep -Milliseconds 100; [T]::Move(30, 0)
  Start-Sleep -Milliseconds 300
  Stop-Process -Id $cli.Id -Force
  Check "servidor detectou a queda e liberou o mouse" (Wait-Log $sLog "conexao perdida, controle voltou ao PC" 7000)
  Start-Sleep -Milliseconds 200
  [T]::Move(-100, 0); Start-Sleep -Milliseconds 100
  Check "mouse local voltou a funcionar ($([T]::Pos()))" ([T]::Pos() -ne $centro)

  Write-Output "8) Senha errada e recusada"
  $bad = Start-Process $Exe -PassThru -ArgumentList "modo=cliente", "senha=errada99", "host=127.0.0.1", "porta=24890", "simular=1", "audio=0", "log=$Dir\bad.log", $noIni
  Check "cliente com senha errada foi recusado" (Wait-Log "$Dir\bad.log" "Senha incorreta")
  Check "servidor registrou a recusa" (Wait-Log $sLog "Conexao recusada")
  Stop-Process -Id $bad.Id -Force

  Write-Output "9) Audio do cliente toca no PC (bipes de teste por ~3 s)"
  $aud = Start-Process $Exe -PassThru -ArgumentList "modo=cliente", "senha=teste1234", "host=127.0.0.1", "porta=24890", "simular=1", "audio_fonte=tom", "silenciar_local=0", "log=$Dir\audio.log", $noIni
  Check "cliente comecou a enviar o som" (Wait-Log "$Dir\audio.log" "Audio: enviando o som para o PC")
  Check "servidor recebeu o formato" (Wait-Log $sLog "Audio: recebendo 48000 Hz")
  Check "servidor abriu a saida de som" (Wait-Log $sLog "Audio: tocando em")
  Start-Sleep -Seconds 2
  Stop-Process -Id $aud.Id -Force
  Check "servidor sem erros de audio" (-not (Select-String -Path $sLog -Pattern "Audio \(reproducao\)" -Quiet))

  Write-Output "10) Area de transferencia (Ctrl+C / Ctrl+V)"
  Add-Type -AssemblyName System.Windows.Forms, System.Drawing
  $clipAntes = Get-Clipboard -Raw
  $doNote = "Do notebook: acao 123 " + [char]0x00E7 + [char]0x00E3 + [char]0x2713
  $clipLog = "$Dir\clip.log"
  $cl = Start-Process $Exe -PassThru -ArgumentList "modo=cliente", "senha=teste1234", "host=127.0.0.1", "porta=24890", "simular=1", "audio=0", "clip_teste=`"$doNote`"", "log=$clipLog", $noIni
  Check "servidor recebeu o texto do cliente" (Wait-Log $sLog "Area de transferencia: recebido texto")
  Start-Sleep -Milliseconds 500
  Check "Ctrl+V no PC cola o texto do cliente" ((Get-Clipboard -Raw) -eq $doNote)
  $doPC = "Do PC: coracao 456 " + [char]0x00E7
  $sha = [Security.Cryptography.SHA256]::Create()
  $hash = (-join ($sha.ComputeHash([byte[]](@(1) + [Text.Encoding]::UTF8.GetBytes($doPC))) | ForEach-Object { $_.ToString("x2") })).Substring(0, 16)
  Set-Clipboard -Value $doPC
  Check "cliente recebeu o texto copiado no PC (conteudo identico)" (Wait-Log $clipLog "recebido texto .*hash=$hash")
  $bmp = New-Object Drawing.Bitmap 64, 32
  $g = [Drawing.Graphics]::FromImage($bmp); $g.Clear([Drawing.Color]::DodgerBlue); $g.Dispose()
  [Windows.Forms.Clipboard]::SetImage($bmp)
  Check "cliente recebeu a imagem copiada no PC" (Wait-Log $clipLog "recebido imagem")
  Start-Sleep -Milliseconds 500
  Check "sem loop (PC enviou so o que foi copiado nele: 2 envios)" ((Select-String -Path $sLog -Pattern "Area de transferencia: enviado").Count -eq 2)
  Stop-Process -Id $cl.Id -Force
  if ($clipAntes) { Set-Clipboard -Value $clipAntes }
}
finally {
  Get-Process Ponte -ErrorAction SilentlyContinue | Stop-Process -Force
  $o = $orig.Split(','); [void][T]::SetCursorPos([int]$o[0], [int]$o[1])
}
Write-Output ""
Write-Output ("Resultado: " + $(if ($falhas -eq 0) { "TODOS OS TESTES PASSARAM" } else { "$falhas FALHA(S)" }))
Write-Output "Logs em $Dir"

