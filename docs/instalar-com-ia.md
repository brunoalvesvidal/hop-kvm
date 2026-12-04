# Instalar com a ajuda de uma IA

Se você usa um assistente de IA que mexe no computador (Claude Code, Codex, Cursor e parecidos),
copie o texto abaixo e cole nele. Faça isso **nos dois computadores**: a IA pergunta qual é qual.

A IA não digita a sua senha e pede autorização antes de mudar o firewall ou a rede.

```text
Quero instalar o "Hop" (Ponte de Periféricos), um programa open source que compartilha mouse,
teclado, som e área de transferência entre dois computadores Windows na mesma rede.
Repositório: https://github.com/brunoalvesvidal/hop-kvm

Vou rodar este pedido nos DOIS computadores. Siga os passos abaixo neste computador:

1. Pergunte se este é o computador PRINCIPAL (o que tem o mouse e o teclado = "servidor") ou o
   SEGUNDO computador (= "cliente"). Se for o servidor, pergunte também de que lado da mesa o
   outro computador fica: direita, esquerda, cima ou baixo.

2. Baixe o repositório para C:\Hop (git clone; sem git, baixe o ZIP de
   https://github.com/brunoalvesvidal/hop-kvm/archive/refs/heads/main.zip e extraia).

3. Antes de compilar, leia o README.md e revise o código em src\ para confirmar que ele faz só o que
   o README descreve: hooks de mouse e teclado, conexão TCP/UDP na rede local e nada enviado para a
   internet. Me diga em poucas linhas o que encontrou. Se algo parecer suspeito, pare e me avise.

4. Compile rodando build.bat. Deve aparecer "Compilado: bin\Ponte.exe".

5. Verifique a rede com Get-NetConnectionProfile. Se ela estiver como "Public", me avise e pergunte
   se posso mudar para "Private" (o firewall bloqueia o programa em rede pública; mudar exige
   administrador).

6. Abra bin\Ponte.exe. Na tela de configuração, EU escolho servidor/cliente e digito a senha (a mesma
   nos dois computadores, de preferência longa). Não digite nem guarde a senha por mim.
   Quando o Firewall do Windows perguntar, eu marco "Redes privadas" e clico em Permitir.

7. Se for o servidor, mostre o endereço IPv4 deste computador (ipconfig), para eu usar no cliente
   caso a descoberta automática não funcione.

8. Pergunte se quero que o programa abra junto com o Windows. Se sim, crie um atalho para
   C:\Hop\bin\Ponte.exe na pasta de inicialização (shell:startup).

9. No final, me explique como usar: levar o mouse até a borda da tela, Ctrl+Alt+P para voltar ao
   principal, e as cores do ícone perto do relógio (cinza = aguardando, verde = conectado,
   azul = controlando o outro, vermelho = senha errada).

Se algo der errado, leia o arquivo bin\ponte.log e a seção "Se não funcionar" do README, explique o
problema e proponha a correção. Não desative o antivírus nem o firewall.
```
