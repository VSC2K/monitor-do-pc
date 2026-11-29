# Monitor do PC

Painel local para acompanhar um PC Windows pelo navegador do Android ou do iPhone. Mostra uso de CPU, GPU, RAM e VRAM, temperaturas disponíveis e, no **Modo jogo**, o título do jogo detectado em primeiro plano.

## Instalação

1. No GitHub, clique em **Code → Download ZIP**. Extraia o ZIP inteiro em uma pasta no PC.
2. Abra `Iniciar-monitor.cmd`. O script compila e inicia o coletor usando o .NET Framework do Windows.
3. Conecte o celular ao Wi‑Fi do mesmo roteador que o PC e abra no navegador o endereço de rede exibido na janela do monitor. Deixe essa janela aberta enquanto quiser acompanhar o PC.
4. Se o Firewall do Windows perguntar, permita o acesso pela **rede privada**. Para abrir o painel em um toque, adicione-o à tela inicial pelo menu do navegador.

## Compatibilidade

| Métrica | Requisito |
| --- | --- |
| Uso de CPU e RAM | Windows 10 ou 11 de 64 bits, com .NET Framework 4.7.2 ou posterior |
| Uso e temperatura da GPU, uso da VRAM | Placa NVIDIA com driver instalado e suporte a NVML |
| Temperatura direta da CPU | AMD Ryzen compatível, LibreHardwareMonitor e PawnIO. Testada com Ryzen 5 5500 |

O painel indica quando uma leitura está indisponível. Os percentuais mostram o uso total do PC. O **Modo jogo** detecta a janela ativa e tenta reconhecer jogos em pastas comuns da Steam, Epic, Riot e Xbox, além de janelas em tela cheia. A detecção varia conforme o jogo e o modo de janela.

## Temperatura do Ryzen

1. Na pasta extraída do monitor, abra `Dependencias\PawnIO_setup.exe` e instale a edição oficial assinada. Faça isso uma vez por PC com Ryzen compatível.
2. Feche qualquer instância anterior do monitor, abra `Iniciar-monitor.cmd` e aceite o pedido de administrador para liberar a leitura do sensor.

O ZIP do projeto já inclui o instalador do [PawnIO](https://pawnio.eu/) e o pacote oficial do [LibreHardwareMonitor 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6) para .NET Framework. O inicializador extrai a biblioteca automaticamente. O código-fonte e os avisos de licença da biblioteca estão disponíveis na [versão 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6), e os avisos também acompanham o ZIP do monitor na pasta `Dependencias`.

A leitura direta permite manter o HWMonitor fechado. Como alternativa, o coletor pode ler a temperatura **Package** de um Ryzen gravada por uma versão do HWMonitor com registro CSV. Pressione **F5** no HWMonitor e deixe o registro ativo. A pasta padrão é `C:\Program Files\CPUID\HWMonitor\logs`. Se usar outra pasta, defina a variável de ambiente `HWMONITOR_LOG_DIR`.

## Modo jogo no Android

Abra o painel e toque em **Modo jogo**. Se o navegador não puder manter a tela ligada pelo endereço HTTP local, conecte o Android ao USB para carregar e ative **Permanecer ativo** nas opções do desenvolvedor. O painel recebe os dados pela rede local.

## Acesso pela rede

Use o endereço exibido pelo coletor no seu PC. O endereço pode mudar conforme a rede. O painel disponibiliza as métricas e o nome do jogo detectado aos dispositivos que alcançam a porta **8765**. Use em uma rede doméstica de confiança. Para acesso apenas no próprio PC, execute `Iniciar-monitor.cmd --local` e abra `http://127.0.0.1:8765/`. Se também quiser a leitura direta da temperatura nesse modo, execute o comando em um terminal como administrador.

## Prompt para criar seu próprio monitor com o ChatGPT

Copie o prompt abaixo para uma conversa no ChatGPT com acesso aos arquivos e ao terminal do seu PC, como o Codex, e abra uma pasta para o projeto.

```text
Quero criar um monitor leve para acompanhar meu PC Windows pelo celular.
Tenho Android e iPhone. Quero consultar os dados de vez em quando e deixar
o Android na mesa com a tela ligada enquanto jogo.

Primeiro, verifique meu hardware e teste quais métricas e sensores
consegue ler diretamente no PC. Se faltar acesso à temperatura da CPU,
identifique uma fonte compatível com meu processador e me peça autorização
antes de instalar um driver ou executar algo como administrador.

Depois, crie um coletor que consuma pouca RAM e um painel responsivo para
abrir pelo Wi-Fi de casa. Quero os nomes da CPU e da GPU, temperaturas
disponíveis e velocímetros para uso de CPU, GPU, RAM e VRAM. Faça um tema
escuro futurista e deixe os números grandes e legíveis no celular.
Adicione um modo jogo que mostre o nome do jogo detectado em primeiro
plano e indique quando o painel perder a conexão.

Teste as leituras no meu PC, meça a RAM usada pelo coletor e confirme que
o painel responde pelo endereço de rede. Indique o que precisa ser
testado no celular. Entregue um inicializador e um README com instalação,
compatibilidade e instruções para abrir o painel nos dois celulares.
```
