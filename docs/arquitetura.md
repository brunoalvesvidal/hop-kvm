# Arquitetura

Um único executável (`Ponte.exe`) com dois modos, definidos em `ponte.ini`:

| Modo | Onde roda | Papel |
|---|---|---|
| `servidor` | PC com mouse e teclado físicos | Captura a entrada e decide quem está no controle |
| `cliente` | Outro computador (ex.: notebook) | Recebe os eventos e os injeta no Windows |

## Arquivos

| Arquivo | Conteúdo |
|---|---|
| `src/Program.cs` | Ponto de entrada: carrega a configuração, garante instância única e inicia o modo |
| `src/Config.cs` | Leitura/gravação do `ponte.ini` (com sobrescrita por argumentos `chave=valor`) e log |
| `src/Native.cs` | Declarações Win32 (hooks, `SendInput`, cursor, DPI) |
| `src/Protocol.cs` | Tipos de mensagem, codificação e mapeamento de posição entre telas |
| `src/SecureChannel.cs` | Handshake por senha, AES-256-CTR, HMAC-SHA256 e enquadramento TCP |
| `src/Server.cs` | Hooks de baixo nível, detecção de borda, envio e descoberta UDP |
| `src/Client.cs` | Conexão/reconexão, descoberta, injeção de mouse e teclado |
| `src/Audio.cs` | Interop WASAPI, captura por loopback, gerador de tom (testes), reprodução com fila e diagnóstico |
| `src/ClipboardSync.cs` | Área de transferência: monitoramento (`WM_CLIPBOARDUPDATE`), envio em pedaços e recepção |
| `src/TrayIcons.cs` | Ícones da bandeja |
| `src/SetupForm.cs` | Tela de configuração da primeira execução |

## Captura (servidor)

- `WH_MOUSE_LL` e `WH_KEYBOARD_LL` instalados na thread principal (que roda o loop de mensagens do WinForms).
- **Modo local:** quando um movimento atinge a borda configurada (e nenhum botão está pressionado,
  e já passaram 300 ms desde o último retorno), envia `Enter` e entra no modo remoto.
- **Modo remoto:** o cursor é fixado no centro da tela e todo evento é engolido (`return 1`).
  O deslocamento de cada movimento é `pt do hook − posição atual do cursor`, ou seja, o movimento já com a
  aceleração do Windows do PC. Um timer recentraliza o cursor a cada 250 ms.
- Eventos injetados (`LLMHF_INJECTED` / `LLKHF_INJECTED`) são ignorados, exceto com `teste=1`.
- Os hooks só enfileiram mensagens; uma thread de envio junta movimentos consecutivos e escreve no socket,
  para o hook nunca bloquear (o Windows remove hooks lentos).
- Os hooks rodam numa thread exclusiva (prioridade alta, só com o laço de mensagens). Até a v1.2 eles
  ficavam na thread da interface, e copiar uma imagem grande no PC (conversão para PNG) atrasava o hook
  o bastante para o Windows desligá-lo em silêncio: o programa seguia conectado, mas o mouse não atravessava.
- Vigia (a cada 1 s): se `GetLastInputInfo` mostra entrada de mouse/teclado mais nova que o último evento
  visto pelos hooks (> 1,5 s), os hooks são reinstalados (no máximo a cada 5 s) e o log registra
  "Hooks reinstalados". Com `teste=1`, a tecla F24 injetada remove os hooks de propósito para testar isso.

## Injeção (cliente)

- O mouse usa posição absoluta (`MOUSEEVENTF_ABSOLUTE | VIRTUALDESK`), com a posição mantida pelo cliente,
  o que evita aplicar a aceleração duas vezes. Se o cursor ficar parado por mais de 150 ms, a posição é
  ressincronizada com `GetCursorPos` (o touchpad pode ter mexido).
- O teclado usa scancode (tecla física); teclas de mídia usam código virtual.
- Ao ultrapassar a borda de volta, envia `Leave` com a posição relativa ao longo da borda.
- Quando recebe `ReleaseAll` ou perde a conexão, solta todas as teclas e botões pressionados.

## Som

- **Cliente:** `LoopbackCapture` abre a saída padrão em modo loopback (`AUDCLNT_STREAMFLAGS_LOOPBACK`) no
  formato de mixagem do Windows, lê pacotes a cada ~10 ms e converte para PCM 16 bits estéreo. Se a saída
  padrão mudar, reabre. Opcionalmente põe a saída local no mudo: o loopback é capturado antes do volume/mudo
  do dispositivo (verificado: o nível capturado é o mesmo com a saída no mudo).
- **Servidor:** `AudioPlayer` abre a saída padrão com `AUTOCONVERTPCM | SRC_DEFAULT_QUALITY` (o Windows
  converte a taxa se precisar). Acumula 50 ms antes de começar, mantém ~30 ms no dispositivo e descarta o
  excesso acima de 200 ms, o que absorve a variação do Wi-Fi e a diferença entre os relógios das placas.
- As threads de áudio usam `timeBeginPeriod(1)` para o `Sleep` ter resolução de 1 ms.
- O envio só começa depois que o servidor anuncia suporte (`Hello`), então versões antigas continuam
  compatíveis. O áudio vai do cliente para o servidor, a direção oposta à do mouse: não atrasa o mouse.

## Área de transferência

- Cada lado registra uma janela invisível com `AddClipboardFormatListener` e lê a área de transferência a cada
  `WM_CLIPBOARDUPDATE`: texto Unicode (enviado em UTF-8) ou imagem (enviada em PNG). Arquivos ainda não.
- **Sem loop:** ignora mudanças cujo dono (`GetClipboardOwner`) é o próprio processo, ou seja, o que acabou de
  chegar do outro lado, e conteúdo com o mesmo hash SHA-256 do último enviado/recebido.
- Ignora conteúdo marcado com `ExcludeClipboardContentFromMonitorProcessing` ou `Clipboard Viewer Ignore`
  (gerenciadores de senha). O conteúdo nunca é registrado no log (no modo `simular=1` só o hash).
- Envio: `ClipStart` + `ClipChunk` de até 16 000 bytes. No servidor os pedaços vão para a fila `Bulk`, que só é
  enviada quando não há mouse/teclado na fila principal. No cliente, uma thread por cópia, cancelada por uma
  cópia mais nova.
- Ao receber, monta um `DataObject` (texto, ou imagem + formato `PNG`) e chama `Clipboard.SetDataObject` na
  thread da interface.

## Protocolo

TCP na porta 24800 (configurável). Descoberta: o servidor envia `PONTE1 <porta>` por broadcast UDP na mesma
porta a cada 2 s enquanto não há cliente.

### Handshake (autenticação mútua por senha)

```
pk = PBKDF2-SHA1(senha, "PontePerifericos/v1/salt", 20000) -> 32 bytes
S -> C : "PNT1" || nS(16)
C -> S : nC(16) || HMAC(pk, "cliente" || nS || nC)
S -> C : HMAC(pk, "servidor" || nS || nC)
sessao = HMAC(pk, "sessao" || nS || nC)
```

Chaves por direção (`s2c`, `c2s`): `enc = HMAC(sessao, "enc dir")`, `mac = HMAC(sessao, "mac dir")`,
`iv = HMAC(sessao, "iv dir")[0..16]`.

### Quadro

```
len(2, LE) || AES-256-CTR(payload) || HMAC-SHA256(mac, seq(8) || len || cifrado)[0..16]
```

`seq` é um contador implícito por direção (protege contra repetição e reordenação). Payload máximo: 16 KB.

### Mensagens (payload)

| Tipo | Código | Corpo | Direção |
|---|---|---|---|
| Move | 1 | dx int16, dy int16 | S→C |
| Button | 2 | botão (0 esq, 1 dir, 2 meio, 3 X1, 4 X2), down | S→C |
| Wheel | 3 | delta int16, horizontal | S→C |
| Key | 4 | vk uint16, scan uint16, flags (bit0 up, bit1 estendida) | S→C |
| Enter | 5 | lado, ratio uint16 | S→C |
| Leave | 6 | ratio uint16 | C→S |
| Ping | 7 | — | ambos, a cada 1 s (timeout de 5 s) |
| ReleaseAll | 8 | — | S→C |
| Hello | 9 | recursos (bit0 = áudio, bit1 = área de transferência) | ambos, após o handshake; S→C também ao ligar/desligar o som |
| AudioFormat | 10 | taxa uint32 (PCM 16 bits estéreo) | C→S, antes dos dados |
| AudioData | 11 | amostras PCM 16 bits estéreo intercaladas | C→S, ~10 ms por mensagem |
| ClipStart | 12 | tipo (1 texto UTF-8, 2 imagem PNG), tamanho uint32 | ambos |
| ClipChunk | 13 | pedaço dos dados (até 16 000 bytes) | ambos, até completar o tamanho |

`lado` = onde o cliente fica em relação ao servidor (0 direita, 1 esquerda, 2 cima, 3 baixo).
`ratio` = posição ao longo da borda, de 0 a 65535.

## Parâmetros de diagnóstico

Além das chaves do `ponte.ini`, aceitos como argumentos `chave=valor`:

- `ini=<caminho>`: usa outro arquivo de configuração.
- `log=<caminho>`: grava o log em outro arquivo.
- `teste=1` (servidor): aceita eventos injetados (usado pelos testes automatizados).
- `simular=1` (cliente): não injeta nada, só registra os eventos no log.
- `clip_teste=<texto>` (cliente): envia esse texto como área de transferência ao conectar (testes).
- `audio_fonte=tom` (cliente): envia bipes de 440 Hz em vez do som capturado (evita realimentação nos testes
  locais).
- `modo=diag-audio [mudo=1] [silencioso=1]`: mostra a saída padrão e mede o nível do que está tocando;
  com `mudo=1` mede também com a saída no mudo.
