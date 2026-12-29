<p align="center">
  <img src="assets/icone.png" width="88" alt="">
</p>

<h1 align="center">BudsBar</h1>

<p align="center">
  <strong>Seus Galaxy Buds4 Pro na barra de tarefas do Windows.</strong><br>
  Bateria, ruído e equalizador a um clique, sem conta e sem internet.
</p>

<p align="center">
  <a href="https://github.com/v-lobo/buds4pro-pc/releases/latest"><strong>Baixar para Windows</strong></a>
</p>

![Três telas do BudsBar: painel recolhido no modo ambiente, painel completo com ruído cancelado e Ajustes com o equalizador](assets/painel.png)

## Veja funcionando

[![Demonstração: o painel abre pelo ícone, troca de modo de ruído, ajusta o equalizador e se recolhe](assets/previa.webp)](assets/budsbar.mp4)

## O que ele faz

- **Bateria:** mostra a carga de cada fone e do estojo. O ícone fica amarelo com 35% ou menos e vermelho com 15% ou menos.
- **Ruído:** alterna entre cancelar, adaptável, ambiente e desativado, com 5 níveis no cancelamento e no som ambiente.
- **Equalizador:** 6 predefinições ou a sua própria curva, em 9 bandas.
- **Gestos:** liga e desliga cada gesto e escolhe o que "pinçar e segurar" faz em cada fone.
- **Automático:** volume adaptável, pausa ao tirar um fone, detecção de voz e de sirenes.
- **Conexão:** conecta e desconecta os fones deste PC.

O painel pode ser recolhido para mostrar só a bateria e os modos, e tem dois temas, **Sólido** e **Glass** (vidro), cada um com a sua transparência ajustável. Fechado, o app usa 21 MB de memória e quase nada do processador.

## Instalar

1. Baixe o `.zip` da [versão mais recente](https://github.com/v-lobo/buds4pro-pc/releases/latest) e extraia a pasta onde quiser.
2. Abra `BudsBar.exe`, com os fones já pareados no Windows.
3. Clique no ícone dos fones ao lado do relógio. Se ele não aparecer, está na setinha `^`: arraste-o para a barra.

O programa não tem assinatura digital, então o Windows pode avisar que ele é desconhecido. Para abrir, clique em **Mais informações** e em **Executar assim mesmo**. Se preferir, [compile você mesmo](docs/desenvolvimento.md).

## Antes de usar

- Requer Windows 11 ou Windows 10 (2004 ou mais novo), de 64 bits. Os testes foram feitos no Windows 11.
- Foi feito e testado só com os Galaxy Buds4 Pro. Outros modelos podem até conectar, mas sem garantia de funcionar.
- Os fones aceitam um app de controle por vez. Se o Galaxy Buds da Samsung estiver aberto, clique em **Usar aqui** no painel.
- A atualização de firmware continua no app da Samsung, que abre pelos Ajustes.

## Créditos

O protocolo foi entendido a partir do [GalaxyBudsClient](https://github.com/timschneeb/GalaxyBudsClient), do app da Samsung para Windows e de testes nos próprios fones. O código foi escrito do zero. [Detalhes técnicos](docs/desenvolvimento.md).

Projeto independente, sem ligação com a Samsung. Galaxy Buds é marca da Samsung Electronics.

## Licença

[MIT](LICENSE). Pode usar, modificar e distribuir, mantendo o aviso de autoria.
