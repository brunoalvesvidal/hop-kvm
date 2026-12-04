# Roadmap

## Concluído

- **v1.0:** mouse e teclado compartilhados pela rede, descoberta automática, senha e criptografia,
  atalho de emergência (Ctrl+Alt+P), retorno automático se a conexão cair, testes automatizados locais.
  Validado entre um PC de mesa (servidor) e um notebook (cliente).
- **v1.1:** som do cliente no fone do PC (loopback WASAPI), mudo automático dos alto-falantes do cliente,
  diagnóstico de áudio (`modo=diag-audio`).
- **v1.2:** área de transferência compartilhada (texto e imagens, nos dois sentidos).
- **v1.2.1:** correção: o Windows podia desligar a captura do mouse no PC após horas de uso (hooks numa
  thread exclusiva + vigia que os reinstala). Só o servidor muda; o cliente da v1.2 continua compatível.

## Próximos passos

1. **Copiar e colar arquivos** entre os computadores (Ctrl+C no Explorer de um, Ctrl+V no outro).
2. **Esconder o cursor do PC** enquanto controla o outro computador.
3. **Microfone:** usar o microfone do headset do PC em chamadas feitas no notebook.
4. **Iniciar com o Windows** por uma opção no menu da bandeja.
5. **Arrastar arquivos** entre os computadores.
6. **Mais de um cliente** (um por borda).

## Ideias

- Ícone próprio e versão assinada, para reduzir alertas de antivírus e do SmartScreen.
- Opção de atraso na borda (segurar no canto por alguns ms antes de trocar), para não atrapalhar o botão
  fechar de janelas maximizadas.
