# Changelog

Formato baseado em [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/). As versões só ganham data quando a tag `v…`
for publicada.

## [Não lançado] v3.1: provas com paradas, duas páginas

Especificação: [`docs/PRD-v3.1-paradas.md`](docs/PRD-v3.1-paradas.md). Decisões de implementação:
[`docs/v3.1/decisoes.md`](docs/v3.1/decisoes.md). Prévias: [`docs/v3.1/preview/`](docs/v3.1/preview/).

### Adicionado
- **Modo com paradas:** numa prova em que o tanque não chega ao fim, depois de uma volta inteira sem fechar o overlay passa
  a guiar o stint até a volta de box, em vez de ficar em `PIT` a prova inteira. Volta ao modo da v3 quando a prova fecha
  sem parar (último stint, amarela longa). Liga sozinho; dá para desligar.
- **Página 1 · Stint:** alvo até a volta de box, `[BOX] em 41.0` na última linha com o chip neutro, âmbar (3 voltas) ou
  vermelho (`BOX esta volta`), e `+1 v −0.05` no azul (quanto economizar para esticar uma volta). Comandos **+1 / −1 volta**
  e **volta de box automática**; pílulas `MÁX`, `BOX ↓`, `JANELA`, `PIT? AMARELA` e `+1 PARADA`.
- No modo com paradas a folga diz `FOLGA ATÉ O BOX`, e com uma parada restante a página 1 mostra `FIM: FALTAM 5.4 L`: o que
  ainda falta de combustível para a bandeirada.
- O log normal registra o plano duas vezes por volta (`LapPlan`): combustível, volta de box, folga e o que falta até o fim.
- **Página 2 · Prova:** paradas que faltam (`PARADAS 7 (6.6)`), combustível a comprar, economia para tirar uma parada
  (`−1 PARADA 2.19 −8% ✗`, e se vale a pena), janela de pit, quanto pôr na próxima parada (`CHEIO` ou o splash final) e o
  consumo dos últimos stints. Pílula `P2`.
- **Troca de página** por atalho (`Ctrl+Shift+P`), por botão do volante e sozinha: P2 no pit road e sob amarela, P1 na
  saída do pit e na verde. No pit road, com o piloto no carro, a P2 aparece sem esmaecer.
- **Botões do volante** (DirectInput, só leitura, sem exclusividade): em Configurações › Botões, "Aprender botão" liga um
  botão a cada comando. Atalhos novos: `Ctrl+Shift+↑`, `Ctrl+Shift+↓`, `Ctrl+Shift+0` e `Ctrl+Shift+P`.
- Configurações › **Provas com paradas**: modo automático/desligado, as duas trocas automáticas de página, margem do splash
  final, tanque manual e limites do chip `BOX`.
- O perfil do carro e da pista aprende a posição da entrada do pit e quanto uma parada custa (campos opcionais; perfis
  antigos carregam sem mudança).

### Mudou
- Voltas com uma casa decimal: as que o tanque dá arredondadas para baixo, as que faltam para cima. A última linha do
  painel fica sempre em 12 px, com textos mais curtos: `74.0 L·31.0 v·falta 32.0` (no PIT, `falta` vai para a linha de
  baixo). O painel compacto e o inativo continuam com voltas inteiras.
- O `settings.json` passa para o esquema 3; o arquivo da v3 é migrado sozinho, com uma cópia em `settings.json.bak`.

### Corrigido
- A entrada do pit podia ser aprendida como a posição do box ao entrar no carro. Um valor salvo por uma versão anterior é
  descartado e aprendido de novo na próxima parada.

### Sem mudança
- As fórmulas do motor de estratégia: o modo com paradas só escolhe quantas voltas o motor considera até o box. Com o modo
  desligado, o overlay é o da v3 (o replay das gravações de referência sai idêntico).
- Orçamento de desempenho: zero alocação por tick; o tick custa +4 % (`docs/perf/v3.1-bench.md`).

## [Não lançado] v3: overlay de leitura rápida

Especificação: [`docs/PRD-v3-leitura-rapida.md`](docs/PRD-v3-leitura-rapida.md). Decisões de implementação:
[`docs/v3/decisoes.md`](docs/v3/decisoes.md). Prévias: [`docs/v3/preview/`](docs/v3/preview/).

### Mudou
- O overlay foi redesenhado para leitura em menos de um segundo, em quatro faixas: **bloco de decisão** na cor do estado
  (`ECONOMIZE 0.08 −3%`, `OK FOLGA 2.7 L`, `PIT FALTAM 2.3 L`), **barra de delta** com a volta atual e a última em relação
  ao alvo, **apoio** (`VOLTA`, `ÚLT`, `MÉD`) e **autonomia** (`74.0 L · dá 31 v · faltam 32` com `ALVO`, `ATÉ` ou `alvo · MÍN`).
- Sem baseline (e no treino sem limite), o painel fica compacto: combustível, `dá N v · M min` e o apoio.
- REC, BoP diferente e alvo estimado (caution) viram pílulas embaixo do painel.
- A prévia do Settings mostra o painel novo e segue as opções na hora.
- O `settings.json` passa para o esquema 2; o arquivo da v2.1 é migrado sozinho na primeira abertura, sem perder nada (o log
  registra a migração; um arquivo ilegível continua indo para `settings.json.corrupt`).

### Adicionado
- Seção **LAYOUT** em Configurações › Overlay e cálculo: barra de delta (liga/desliga), escala da barra (±0,05 a ±0,50 L/v,
  padrão ±0,20), complemento do vermelho em `%` ou `s/v`, e `MÉD` no apoio (liga/desliga).

### Removido
- A linha de insight (e a opção que a escondia): o que ela dizia está no bloco de decisão e nas pílulas.

### Sem mudança
- As fórmulas do motor de estratégia, a histerese de 1,5 s, a captura e os perfis.
- Orçamento de desempenho: zero alocação por tick e no máximo 10 redesenhos por segundo (nenhum com o carro parado).
