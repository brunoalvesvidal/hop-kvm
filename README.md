# Ponte de Periféricos

Use o mouse e o teclado de um PC para controlar outro computador Windows pela rede,
como se fossem um monitor extra: leve o cursor até a borda da tela e ele passa para o outro computador.

> Status: v1.0, mouse e teclado funcionando entre um PC de mesa e um notebook.
> Próximos passos em [`docs/roadmap.md`](docs/roadmap.md).

## O que faz

- O mouse atravessa a borda da tela do PC e passa a controlar o outro computador. Volta pela borda oposta.
- Repassa movimento, cliques (inclusive botões laterais), roda vertical e horizontal e todas as teclas.
- **Ctrl+Alt+P** devolve o controle ao PC na hora (botão de emergência).
- Se a conexão cair, mouse e teclado voltam ao PC automaticamente.
- O notebook encontra o PC sozinho na rede local (descoberta por broadcast UDP).
- Conexão autenticada por senha e criptografada (AES-256-CTR + HMAC-SHA256).
- Um único `.exe` de ~40 KB, sem instalação e sem dependências.

## Requisitos

- Windows 10 ou 11 nos dois computadores (usa o .NET Framework 4, que já vem no Windows).
- Os dois na mesma rede local.

## Compilar

```bat
build.bat
```

Gera `bin\Ponte.exe` com o compilador C# que já vem no Windows (`csc.exe` do .NET Framework 4).
Não precisa de Visual Studio nem do .NET SDK.

## Usar

1. **No PC com mouse e teclado:** abra `bin\Ponte.exe`, escolha *servidor*, defina uma senha e o
   lado em que o outro computador fica na mesa. Permita no Firewall do Windows (rede privada).
2. **No outro computador:** compile ou copie o `Ponte.exe`, abra, escolha *cliente* e use a mesma senha.
   Deixe o IP vazio para encontrar o PC automaticamente.
3. Leve o mouse até a borda da tela.

A configuração fica em `ponte.ini`, ao lado do `Ponte.exe` (modelo em [`ponte.ini.example`](ponte.ini.example)).
Apague o arquivo para abrir a tela de configuração de novo.

O ícone na bandeja do Windows mostra o estado: cinza (aguardando), verde (conectado),
azul (controlando o outro computador) e vermelho (senha errada). Com o botão direito você vê
o status, abre o log ou sai.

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
repasse de mouse e teclado, retorno, atalho de emergência, queda de conexão e senha errada.
**O teste move o mouse sozinho por alguns segundos**: não mexa nele enquanto roda.

## Limitações conhecidas

- Janelas abertas *como administrador* no cliente não recebem a entrada remota, a menos que o
  `Ponte.exe` do cliente também rode como administrador (UIPI do Windows).
- `Ctrl+Alt+Del` e `Win+L` não podem ser repassados (protegidos pelo Windows).
- O teclado é enviado por tecla física (scancode): use o mesmo layout nos dois computadores (ex.: ABNT2).
- O cursor do PC fica parado no centro da tela enquanto controla o outro computador.

## Documentação

- [`docs/arquitetura.md`](docs/arquitetura.md): como funciona por dentro (hooks, protocolo, criptografia).
- [`docs/roadmap.md`](docs/roadmap.md): o que vem a seguir.
