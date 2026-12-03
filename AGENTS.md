# Regras do projeto

## Contexto

- Projeto pessoal para Windows: compartilhar mouse e teclado entre um PC de mesa (servidor) e um notebook
  (cliente) pela rede. Detalhes em `docs/arquitetura.md`; próximos passos em `docs/roadmap.md`.
- Quem desenvolve só tem acesso ao PC de mesa. O cliente real (notebook) é testado pelo dono do projeto,
  então mudanças no cliente precisam de instruções claras de teste.

## Código

- C# 5 compilado pelo `csc.exe` do .NET Framework 4 que vem no Windows (`build.bat`). Sem NuGet, sem SDK.
  Isso significa **não usar** recursos do C# 6 ou mais novos: `$"..."`, `?.`, `nameof`, membros com `=>`,
  inicializadores de propriedade automática, `out var`, tuplas.
- Um arquivo por responsabilidade em `src/` (namespace `Ponte`). Identificadores em inglês;
  textos para o usuário, logs e comentários em português.
- Callbacks dos hooks de baixo nível precisam ser rápidos: só enfileirar, nunca fazer E/S de rede nem
  operações bloqueantes neles.
- Mudanças no protocolo exigem atualizar `docs/arquitetura.md` e manter servidor e cliente compatíveis
  (os dois `.exe` precisam ser atualizados juntos; versão do protocolo em `"PNT1"`).
- Nunca registrar teclas digitadas no log, exceto no modo `simular=1`, que existe para testes.

## Fluxo

- Compilar com `build.bat` e rodar `tests\teste_local.ps1` antes de cada commit
  (o teste move o mouse por alguns segundos).
- Commits em inglês, no imperativo, curtos (ex.: `Add shared clipboard`).
- `bin/`, `ponte.ini` (contém a senha) e logs nunca vão para o Git.
