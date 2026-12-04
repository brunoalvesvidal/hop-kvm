# Hop (Ponte de Periféricos)

Use **um mouse e um teclado em dois computadores Windows**, como se o segundo fosse um monitor extra:
leve o cursor até a borda da tela e ele passa para o outro computador. O som do segundo computador sai
no fone do primeiro, e o **Ctrl+C / Ctrl+V** funciona entre os dois.

> Versão 1.2.1. Gratuito, sem instalação, sem conta e sem internet: tudo fica na sua rede local.
> Próximos passos em [`docs/roadmap.md`](docs/roadmap.md).

**Quer que uma IA (Claude Code, Codex, Cursor...) faça a instalação por você?** Copie o prompt de
[`docs/instalar-com-ia.md`](docs/instalar-com-ia.md).

## Como instalar (passo a passo)

**Você precisa de:** dois computadores com Windows 10 ou 11, ligados na **mesma rede** (Wi-Fi ou cabo).
Chamamos de **principal** o computador que tem o mouse e o teclado que você vai usar, e de **segundo**
o outro.

### 1. Baixar e preparar (faça nos DOIS computadores)

1. Nesta página do GitHub, clique no botão verde **Code → Download ZIP**.
2. Clique com o botão direito no arquivo baixado → **Extrair tudo** → **Extrair**.
3. Na pasta extraída, dê dois cliques em **`build.bat`**. Uma janela preta mostra `Compilado: bin\Ponte.exe`
   e fecha. Pronto: o programa é o **`bin\Ponte.exe`**.

> Se o Windows mostrar *"O Windows protegeu o computador"*, clique em **Mais informações → Executar assim
> mesmo**. O aviso aparece porque o programa é novo e não tem assinatura digital, não por ter vírus.
> O `build.bat` gera o programa a partir do código desta página, com o compilador que já vem no Windows.

### 2. No computador principal

1. Abra **`bin\Ponte.exe`**. Aparece a tela de configuração.
2. Marque **"O PC que tem o mouse e o teclado (servidor)"**.
3. Crie uma **senha** (de preferência longa, ex.: três palavras). Você vai usar a mesma no segundo computador.
4. Em **"Onde fica o outro computador"**, escolha o lado da mesa em que ele está: direita, esquerda, cima
   ou baixo.
5. Clique em **Salvar e iniciar**.
6. Quando o **Firewall do Windows** perguntar, marque **Redes privadas** e clique em **Permitir acesso**.

### 3. No segundo computador

1. Abra **`bin\Ponte.exe`**.
2. Marque **"O outro computador, que vai ser controlado (cliente)"**.
3. Digite **a mesma senha**.
4. Deixe o campo de **IP vazio**: ele encontra o computador principal sozinho.
5. Clique em **Salvar e iniciar** e permita no Firewall, como no principal.

### 4. Usar

- Leve o mouse até a **borda escolhida** e ele passa para o segundo computador. Para voltar, vá até a
  borda oposta da tela dele.
- **Ctrl+Alt+P** devolve o mouse ao computador principal na hora.
- Uma **bolinha perto do relógio** mostra o estado: **cinza** (aguardando), **verde** (conectado),
  **azul** (controlando o outro computador), **vermelha** (senha errada). Com o botão direito nela você
  liga/desliga o som e a área de transferência, abre o log ou sai.
- **Abrir junto com o Windows:** `Win+R` → digite `shell:startup` → Enter → coloque nessa pasta um atalho
  para o `Ponte.exe` (nos dois computadores).
- Para refazer a configuração, feche o programa (bolinha → Sair), apague o arquivo `bin\ponte.ini` e abra
  o `Ponte.exe` de novo.

### Se não funcionar

| Problema | Solução |
| --- | --- |
| A bolinha fica **cinza** e não conecta | Nos dois computadores, a rede precisa estar como **Privada**: *Configurações → Rede e Internet → Wi-Fi (ou Ethernet) → propriedades da rede → Rede privada*. Em rede pública o firewall bloqueia. |
| Continua cinza, mesmo com rede privada | Algumas redes (principalmente de empresas) bloqueiam a busca automática. No principal, abra o Prompt de Comando, digite `ipconfig` e anote o **Endereço IPv4**. No segundo, refaça a configuração (veja acima) e coloque esse número no campo de IP. |
| A bolinha fica **vermelha** | A senha está diferente nos dois computadores. Refaça a configuração de um deles. |
| O mouse passa, mas o teclado digita caracteres errados | Os dois computadores precisam usar o mesmo layout de teclado (ex.: Português Brasil ABNT2). |
| Uma janela do segundo computador não responde ao mouse | Janelas abertas *como administrador* não aceitam controle de outros programas. Abra o `Ponte.exe` do segundo computador também como administrador. |
| O antivírus bloqueou ou apagou o programa | Programas que capturam teclado e mouse e usam a rede às vezes são confundidos com programas maliciosos. Em computadores da empresa, fale com o TI antes de liberar. |
| Outro problema | Bolinha → **Abrir log**: o arquivo mostra o que aconteceu. |

**Segurança:** a conexão é protegida por senha e criptografada. Quem estiver na mesma rede e souber a
senha consegue controlar o seu computador, então use uma senha que só você saiba. Nada é enviado para a
internet, e o que você digita ou copia não fica gravado em lugar nenhum.

## Detalhes técnicos

- O mouse atravessa a borda da tela do PC e passa a controlar o outro computador. Volta pela borda oposta.
- Repassa movimento, cliques (inclusive botões laterais), roda vertical e horizontal e todas as teclas.
- Se a conexão cair, mouse e teclado voltam ao PC automaticamente.
- O cliente encontra o servidor sozinho na rede local (descoberta por broadcast UDP, porta 24800).
- Conexão autenticada por senha e criptografada (AES-256-CTR + HMAC-SHA256).
- Um único `.exe` de ~70 KB, sem instalação e sem dependências. O `build.bat` compila com o `csc.exe`
  do .NET Framework 4, que já vem no Windows (não precisa de Visual Studio nem do .NET SDK).
- A configuração fica em `ponte.ini`, ao lado do `Ponte.exe` (modelo em [`ponte.ini.example`](ponte.ini.example)).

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

**Por que compilar em cada computador:** serviços de e-mail e mensageiros bloqueiam arquivos `.exe`, e o
antivírus desconfia mais de um `.exe` baixado do que de um gerado na própria máquina pelo `build.bat`.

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
