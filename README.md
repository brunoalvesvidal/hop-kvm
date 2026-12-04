# Ponte de Periféricos

Use o mouse e o teclado de um PC para controlar outro computador Windows pela rede,
como se fossem um monitor extra: leve o cursor até a borda da tela e ele passa para o outro computador.

> Status: v1.2.1, mouse, teclado, som do notebook no fone do PC e área de transferência compartilhada.
> Próximos passos em [`docs/roadmap.md`](docs/roadmap.md).

## O que faz

- O mouse atravessa a borda da tela do PC e passa a controlar o outro computador. Volta pela borda oposta.
- Repassa movimento, cliques (inclusive botões laterais), roda vertical e horizontal e todas as teclas.
- **Ctrl+Alt+P** devolve o controle ao PC na hora (botão de emergência).
- Se a conexão cair, mouse e teclado voltam ao PC automaticamente.
- O notebook encontra o PC sozinho na rede local (descoberta por broadcast UDP).
- Conexão autenticada por senha e criptografada (AES-256-CTR + HMAC-SHA256).
- **Som:** o que toca no outro computador sai no fone/caixa de som do PC (e os alto-falantes do outro
  computador ficam no mudo enquanto isso, para não ouvir em dobro).
- **Área de transferência:** Ctrl+C num computador, Ctrl+V no outro (texto e imagens, nos dois sentidos).
- Um único `.exe` de ~70 KB, sem instalação e sem dependências.

## Requisitos

- Windows 10 ou 11 nos dois computadores (usa o .NET Framework 4, que já vem no Windows).
- Os dois na mesma rede local.

## Baixar e compilar

Nos **dois** computadores:

1. Baixe o projeto: no GitHub, *Code → Download ZIP* e *Extrair tudo* (ou `git clone`).
2. Dê dois cliques em `build.bat`. Ele gera `bin\Ponte.exe` com o compilador C# que já vem no Windows
   (`csc.exe` do .NET Framework 4). Não precisa de Visual Studio nem do .NET SDK.

Compilar em cada computador evita mandar o `.exe` por e-mail ou mensageiro, que costumam bloqueá-lo.

## Usar

1. **No PC com mouse e teclado:** abra `bin\Ponte.exe`, escolha *servidor*, defina uma senha e o
   lado em que o outro computador fica na mesa.
2. **No outro computador:** abra `bin\Ponte.exe`, escolha *cliente* e use a mesma senha.
   Deixe o IP vazio para encontrar o PC automaticamente.
3. Quando o Firewall do Windows perguntar (nos dois computadores), marque **Redes privadas** e permita.
4. Leve o mouse até a borda da tela.

Dicas:

- A rede do Wi-Fi/cabo precisa estar como **Privada** no Windows (*Configurações → Rede e Internet →
  propriedades da rede*). Em rede *Pública* o firewall bloqueia a conexão e a descoberta automática.
- Use uma senha longa (ex.: três ou quatro palavras). Qualquer pessoa na mesma rede que souber a senha
  consegue controlar o seu computador.
- Se a descoberta automática não achar o PC (algumas redes bloqueiam broadcast), coloque o IP do PC no
  campo *host* do cliente (no PC: `ipconfig` → *Endereço IPv4*).

A configuração fica em `ponte.ini`, ao lado do `Ponte.exe` (modelo em [`ponte.ini.example`](ponte.ini.example)).
Apague o arquivo para abrir a tela de configuração de novo.

O ícone na bandeja do Windows mostra o estado: cinza (aguardando), verde (conectado),
azul (controlando o outro computador) e vermelho (senha errada). Com o botão direito você vê
o status, abre o log ou sai.

### Som

O cliente captura tudo o que está tocando na saída de som dele (loopback do WASAPI) e envia ao PC,
que toca na saída padrão (ex.: o headset). Liga/desliga pelo menu da bandeja nos dois lados:

- No PC: *Tocar o som do outro computador* (`audio=` no `ponte.ini`).
- No cliente: *Enviar o som para o PC* (`audio=`) e *Silenciar os alto-falantes deste computador enquanto
  envia* (`silenciar_local=`). O mudo é desfeito ao desligar o envio, ao sair ou se a conexão cair.

O volume é controlado no PC. Atraso típico: ~100 ms (bom para música e chamadas; em vídeo pode haver
um leve atraso da voz em relação à imagem).

Para diagnosticar o som: `Ponte.exe modo=diag-audio` mostra a saída padrão, o formato e o nível do que
está tocando.

### Área de transferência

Tudo o que você copia (Ctrl+C) num computador vai na hora para o outro, pronto para o Ctrl+V. Funciona com
**texto e imagens** nos dois sentidos. Liga/desliga pelo menu da bandeja (*Compartilhar a área de
transferência*) ou `area_transferencia=` no `ponte.ini`. Limite por cópia: 20 MB (`area_max_mb=`).

- Cópias grandes vão em segundo plano, com prioridade menor que o mouse e o teclado.
- O que gerenciadores de senha marcam como sigiloso não é enviado, e o conteúdo copiado nunca vai para o log.

**Iniciar com o Windows:** `Win+R` → `shell:startup` → coloque ali um atalho para o `Ponte.exe`.

### Levar o programa para o outro computador

Serviços de e-mail bloqueiam arquivos `.exe`, e o antivírus pode desconfiar de um programa que captura
teclado e mouse e envia pela rede. O caminho mais simples é clonar o repositório (ou copiar a pasta `src`
e o `build.bat`) no outro computador e rodar `build.bat` lá. Pendrive ou Google Drive também funcionam.
Na primeira execução o SmartScreen pode avisar: *Mais informações → Executar assim mesmo*.

## Testes

```powershell
powershell -ExecutionPolicy Bypass -File tests\teste_local.ps1
```

Sobe servidor e cliente simulado na mesma máquina e verifica conexão, passagem pela borda,
repasse de mouse e teclado, retorno, atalho de emergência, recuperação dos hooks, queda de conexão,
senha errada, som e área de transferência. Funciona com qualquer resolução e número de monitores.
**O teste move o mouse sozinho por uns 30 segundos**: não mexa nele enquanto roda (mexer causa falhas
falsas). Ele também fecha qualquer `Ponte.exe` aberto; abra de novo depois.

## Limitações conhecidas

- Janelas abertas *como administrador* no cliente não recebem a entrada remota, a menos que o
  `Ponte.exe` do cliente também rode como administrador (UIPI do Windows).
- `Ctrl+Alt+Del` e `Win+L` não podem ser repassados (protegidos pelo Windows).
- O teclado é enviado por tecla física (scancode): use o mesmo layout nos dois computadores (ex.: ABNT2).
- O cursor do PC fica parado no centro da tela enquanto controla o outro computador.
- Área de transferência: copiar **arquivos** (no Explorer) ainda não é suportado, só texto e imagens.
- Som: os relógios das duas placas de som nunca são idênticos; para o atraso não crescer, o PC descarta
  um pedacinho de áudio quando acumula mais de 200 ms (um estalo raro em sessões longas).
- Se o programa do cliente for fechado à força (Gerenciador de Tarefas), o mudo que ele colocou nos
  alto-falantes só é desfeito na próxima vez que ele abrir (ou pelo ícone de volume do Windows).

## Documentação

- [`docs/arquitetura.md`](docs/arquitetura.md): como funciona por dentro (hooks, protocolo, criptografia).
- [`docs/roadmap.md`](docs/roadmap.md): o que vem a seguir.
