# FuelPace: guia de teste no Windows

Este guia vem no zip como `LEIA-ME.md`. Leva uns 15 minutos para o primeiro teste.

## 1. Baixar

- No GitHub: aba **Actions**, último run verde da branch em teste (`feat/v3.1-paradas` para a v3.1), seção **Artifacts**, baixar `fuelpace-windows` (um zip; descompactado, tem a pasta `out/` com os dois zips):
  - `FuelPace-<versão>-win-x64-debug.zip`: **use este para testar** (traz o modo debug ligado e o FakeSim).
  - `FuelPace-<versão>-win-x64.zip`: versão normal, sem debug.
- A página de **Releases** só passa a ter os zips quando uma versão (tag `v…`) for publicada.

## 2. Instalar

1. Descompacte numa pasta fixa, por exemplo `C:\FuelPace`.
2. Rode `FuelPace.Agent.exe`. O Windows SmartScreen pode avisar, porque o exe não é assinado: clique em **Mais informações › Executar assim mesmo**.
3. O ícone aparece na bandeja (perto do relógio). Clique com o botão **direito** para o menu; **duplo clique** abre as configurações. Um clique simples com o botão esquerdo não faz nada.
4. O ponteiro sobre o ícone mostra `FuelPace <versão>` (ou `FuelPace (debug) <versão>` com o modo debug ligado).

## 3. iRacing em janela sem borda

O overlay não aparece sobre o modo tela cheia exclusivo. No iRacing, use **janela sem borda** (borderless). O Settings avisa se detectar tela cheia.

## 3a. Quando o overlay aparece (importante)

A opção **Ocultar fora da pista** (Configurações › Overlay e cálculo) vem **ligada**. Com ela, o overlay só aparece com o iRacing aberto **e** o estado ativo: o carro na pista, numa sessão com limite de voltas ou de tempo. Ele some:

- sem o iRacing (ou antes de o iRacing entrar numa sessão);
- depois de **mais de 3 s** em INATIVO: pit lane, box, garagem, fora do carro, **replay** e sessões **sem limite** (como Test Drive).

Ou seja: no primeiro teste, na garagem ou num Test Drive, só o ícone da bandeja aparece, e isso **não é defeito**. Para ver o overlay parado, aperte **Ctrl+Shift+F** (o modo edição sempre mostra) ou desmarque **Ocultar fora da pista**.

**Para o checklist (seção 10) e para o PERF-01 (seção 11):** desmarque **Ocultar fora da pista** e use uma sessão **com limite de voltas ou de tempo** (treino offline com tempo, ou corrida contra a IA). Assim o overlay fica na tela o tempo todo.

## 4. Modo debug

O zip `-debug` já vem com o arquivo `FuelPace.debug` ao lado do exe, que liga o modo debug. Nesse caso a caixa **Modo debug** do Settings aparece marcada e desabilitada, com o aviso "Ativado pelo arquivo FuelPace.debug" (para desligar, apague o arquivo e reabra o Agent). Com o zip normal, ligue em **Configurações › Diagnóstico › Modo debug**. No modo debug o menu da bandeja ganha **Inserir marcador**, **Gerar pacote de diagnóstico** e **Abrir pasta de logs**, e a telemetria completa da sessão é gravada.

**Espaço em disco**, tudo em `%APPDATA%\FuelPace\`:
- `logs\`: arquivos de 20 MB, **no máximo 200 MB** no total (os mais antigos são apagados).
- `recordings\` (só no modo debug): cerca de 450 MB por hora com 64 carros, **no máximo `MaxRecordingsGB`** (padrão **2 GB**, em `settings.json`, `debug.maxRecordingsGB`); as mais antigas são apagadas.
- Para liberar espaço, feche o Agent (Bandeja › Sair) e apague as pastas.

## 5. Primeira sessão (captura)

1. Abra o iRacing e entre na pista. Botão direito no ícone da bandeja › **Abrir configurações** (ou duplo clique no ícone) › **Captura**.
2. Marque **Capturar voltas** e rode de 8 a 15 voltas.
3. Desmarque e confira o resumo (voltas válidas, consumo médio, baseline).

## 6. Corrida

Use o overlay numa corrida (ou treino com limite de voltas/tempo). Desde a v3 ele é de **leitura rápida**, em quatro faixas:

1. **Decisão** (fundo na cor do estado): `ECONOMIZE 0.08 −3%` no vermelho (economize 0,08 L por volta), `OK FOLGA 2.7 L` no azul (sobram 2,7 L), `PIT FALTAM 2.3 L` quando não fecha nem economizando.
2. **Barra de delta** (só no azul e no vermelho): a linha do meio é o alvo por volta, o marcador é a volta atual (projeção) e o traço fino é a última volta; à esquerda gasta menos, à direita mais. Na ponta da escala o marcador vira um triângulo.
3. **Apoio:** `VOLTA`, `ÚLT` e `MÉD` (L/volta).
4. **Autonomia:** `74.0 L·31.0 v·falta 32.0` (combustível, quantas voltas ele dá e quantas faltam, com uma casa decimal desde a v3.1) e, à direita, `ALVO` (vermelho: o que é preciso fazer por volta), `ATÉ` (azul: o máximo que dá para gastar) ou `alvo · MÍN` (PIT, com `falta N.N` na linha de baixo). As voltas que o tanque dá são arredondadas para baixo e as que faltam, para cima: `31.0 v·falta 31.1` já diz que não fecha.

Embaixo do painel aparecem pílulas quando valem: `● REC 4/9` (captura ligada), `BoP≠` (baseline com BoP ou tanque diferentes) e `~ CAUTION` (alvo estimado durante bandeira amarela). Sem baseline, o painel fica **compacto**: combustível, `dá N v · M min` e o apoio. Não existe mais a linha de insight.

Na seção **LAYOUT** de **Configurações › Overlay e cálculo** dá para desligar a barra, mudar a escala dela (±0,05 a ±0,50 L/v), trocar o complemento do vermelho de `%` para segundos por volta (`s/v`, precisa de baseline com ajuste consumo × tempo) e tirar o `MÉD` do apoio. A prévia da tela muda na hora.

## 6a. Provas com paradas (v3.1)

Numa prova em que o tanque não chega ao fim (endurance, ou qualquer prova com parada obrigatória), o overlay da v3 ficava em `PIT` o tempo todo. Na v3.1 ele percebe isso sozinho: depois de **uma volta inteira** sem conseguir fechar a prova, entra no **modo com paradas** e passa a guiar o **stint**, até a volta de box. Quando a prova volta a fechar sem parar (último stint, amarela longa), ele volta ao modo da v3 depois de mais uma volta. Dá para desligar em **Configurações › Provas com paradas**.

**Página 1 · Stint** (no modo com paradas):
- O alvo (`ALVO`/`ATÉ`) é o do stint: chegar à **volta de box** planejada, não à bandeirada. O bloco nunca mostra `PIT` nesse modo.
- Última linha: `98.0 L · [BOX] em 41.0`: o chip `BOX` e quantas voltas faltam até o box. O chip é neutro, fica **âmbar** com 3 voltas ou menos e **vermelho** (`BOX esta volta`) com 1 ou menos.
- No azul o bloco diz `FOLGA ATÉ O BOX`: é o que sobra no tanque **na volta de box**, não na bandeirada.
- Quando falta só uma parada, aparece embaixo, em âmbar, `FIM: FALTAM 5.4 L`: o combustível que ainda falta para chegar ao fim. Enquanto essa linha estiver na tela, você precisa parar.
- No azul, à direita do bloco, `+1 v −0.05`: quanto baixar por volta para esticar o stint em uma volta.
- A volta de box é escolhida no primeiro cruzamento da linha depois de reabastecer e fica fixa durante o stint. **Ctrl+Shift+↑** (+1 volta) e **Ctrl+Shift+↓** (−1 volta) ajustam; **Ctrl+Shift+0** volta ao automático. Um `+1` que não fecha é recusado e aparece a pílula `MÁX`. Se você gastar mais do que podia, a volta de box cai sozinha e aparece `BOX ↓`.
- Pílulas novas: `JANELA` (a janela de pit está aberta), `PIT? AMARELA` (amarela com a janela aberta) e `+1 PARADA` (parar na volta escolhida acrescenta uma parada).

**Página 2 · Prova:** `PARADAS 7 (6.6)` e quanto combustível ainda falta comprar; `−1 PARADA 2.19 −8%` com `✓` (dá para tirar uma parada economizando) ou `✗`; a janela de pit (`JANELA 7–25 v`) e quanto pôr na próxima parada (`PRÓX: CHEIO`, ou os litros do splash final); e o consumo médio dos últimos stints (`STINTS 2.37 · 2.41 · 2.39*`, o atual com `*`). A pílula `P2` mostra que é a página 2.

**Troca de página:** **Ctrl+Shift+P** alterna. Sozinha, ela vai para a P2 ao entrar no pit road e sob amarela, e volta para a P1 ao sair do pit road e na bandeira verde (saindo do pit sob amarela, a P2 fica até a verde). No pit road, com você no carro, a P2 aparece normal, sem esmaecer, para conferir `PARADAS` e `PRÓX` no box. Fora do carro (colega pilotando, garagem, replay) o overlay fica inativo como antes. As duas regras automáticas podem ser desligadas em **Configurações › Provas com paradas**.

**Botões do volante:** em **Configurações › Botões**, clique em **Aprender botão** na linha do comando e aperte o botão do volante (10 s). Use botões que **não** estejam mapeados no iRacing. Os atalhos de teclado dos quatro comandos também mudam ali.

Também em **Provas com paradas**: a margem do splash final (padrão 1 volta), o tanque manual (quando o automático não serve) e os limites do chip (âmbar 3, vermelho 1). O FuelPace aprende sozinho onde fica a entrada do pit e quanto tempo uma parada custa, e guarda isso no perfil do carro e da pista.

## 7. Durante o teste: marcadores

Aperte **Ctrl+Shift+M** sempre que algo parecer errado (aparece um aviso "Marcador N" na bandeja). Se puder, anote o número e o que viu.

Outros atalhos: **Ctrl+Shift+F** modo edição (arrastar o overlay), **Ctrl+Shift+H** mostrar/ocultar (mudam em Configurações › Overlay e cálculo); **Ctrl+Shift+P** página, **Ctrl+Shift+↑/↓** ±1 volta no stint e **Ctrl+Shift+0** volta de box automática (mudam em Configurações › Botões). Confira se nenhum deles é um atalho seu no iRacing: o atalho registrado pelo FuelPace não chega ao jogo.

## 8. Depois: gerar o pacote

Bandeja › **Gerar pacote de diagnóstico** (ou Configurações › Diagnóstico › **Gerar pacote**). Sai um `FuelPace-diag-AAAAMMDD-HHMMSS.zip` na Área de Trabalho.

**Privacidade:** as gravações contêm o YAML da sessão, com o **seu nome e o seu ID do iRacing** e os **nomes e IDs dos outros pilotos**. Mande o pacote **em particular**, nunca em issue ou fórum público. Se preferir, desmarque **Incluir gravações** (Configurações › Diagnóstico) para gerar um pacote sem elas (mas aí fica mais difícil reproduzir o problema). Os logs não têm nomes de pilotos.

## 9. Enviar

Copie o zip para a máquina Linux em `~/Documentos/dev/github/iracing-fuel-pace/feedback/` (a pasta é ignorada pelo git) e passe o nome do arquivo e as anotações dos marcadores.

## 10. Checklist

Antes: desmarque **Ocultar fora da pista** e use uma sessão com limite de voltas ou de tempo (seção 3a). Marque o que funcionou; anote o que não.

**Critério 5: travado**
- [ ] Em modo travado, clicar sobre o overlay clica no iRacing (o clique passa).
- [ ] O overlay não aparece no Alt+Tab nem na barra de tarefas.

**Critério 6: posição, escala, opacidade**
- [ ] Posição, escala e as duas opacidades continuam iguais depois de fechar e abrir o Agent.
- [ ] Funciona em um segundo monitor (escolha em Overlay e cálculo › Monitor).
- [ ] Ocultar/mostrar (Ctrl+Shift+H) e modo edição (Ctrl+Shift+F) funcionam.

**Critério 7: reconexão**
- [ ] Fechar o iRacing e abrir de novo com o Agent aberto: o overlay volta a mostrar dados sozinho.

**Critério 12: captura**
- [ ] Ligar **Capturar voltas**, fechar o Settings, completar voltas, reabrir: as voltas aparecem no resumo e a captura continua ativa.
- [ ] A caixa **Capturar voltas** só existe no Settings (não há outro lugar).

**Os estados do overlay (v3, leitura rápida)**
- [ ] VERMELHO: bloco vermelho `ECONOMIZE 0.xx −N%`, marcador da barra à direita do alvo, `ALVO` na última linha.
- [ ] AZUL: bloco azul `OK FOLGA x.x L`, marcador à esquerda do alvo, `ATÉ` na última linha.
- [ ] Lift & coast: ao economizar, o marcador cruza a linha do alvo e muda de cor antes de o bloco trocar de vermelho para azul (o bloco espera 1,5 s).
- [ ] NÃO FACTÍVEL: bloco cinza `PIT FALTAM x.x L`, **sem barra**, última linha em duas partes (`alvo x.xx · MÍN y.yy` e `faltam N`).
- [ ] SEM BASELINE (carro/pista sem captura): painel compacto, `74.0 L` grande, `dá N v · M min`, apoio; sem `ALVO —` nem "Sem baseline para …".
- [ ] INATIVO (esmaecido, só combustível e autonomia, como `74.0 L … dá 31 v · 41 min`; sem nenhuma média ainda, só o combustível, nunca `dá — v`): no pit, garagem ou replay (com **Ocultar fora da pista** desmarcado; marcado, ele some depois de 3 s).
- [ ] Pílulas: `● REC v/t` com a captura ligada; `~ CAUTION` e `~` antes do alvo em bandeira amarela numa corrida por tempo.
- [ ] Os números do overlay batem com o que você vê no carro (combustível do iRacing, voltas restantes).

**Seção LAYOUT (Configurações › Overlay e cálculo)**
- [ ] Desmarcar **Barra de delta**: a barra some e o painel encolhe; ligar de novo: volta.
- [ ] Mudar a **Escala da barra**: o marcador se aproxima do alvo com escala maior.
- [ ] **Complemento do vermelho** em `s/v`: no vermelho aparece `+x.x s` no lugar de `−N%` (sem baseline com ajuste consumo × tempo continua `%`).
- [ ] Desmarcar **Mostrar MÉD**: a faixa de apoio fica com `VOLTA` e `ÚLT`.
- [ ] A prévia da tela muda na hora em cada uma das quatro opções.

**Provas com paradas (v3.1, V31-13)**: numa prova com pelo menos 2 paradas (pode ser contra a IA, com tanque pequeno ou prova longa).
- [ ] Depois de uma volta em que a prova não fecha sem parar, a P1 passa para o modo com paradas: bloco azul ou vermelho (nunca `PIT`), `[BOX] em N.N` na última linha.
- [ ] (a) Dá para ler `BOX em` e a cor do chip a cada volta **sem segundo olhar**; o chip fica âmbar com 3 voltas e vermelho (`BOX esta volta`) na volta do box.
- [ ] (b) Use `+1 v` pelo **botão do volante** pelo menos uma vez (ligue o botão em Configurações › Botões › Aprender botão): `box em` sobe 1 volta e o alvo baixa. Um `+1` que não fecha mostra `MÁX`.
- [ ] `−1` e "voltar ao automático" pelo volante ou pelo teclado (Ctrl+Shift+↓, Ctrl+Shift+0).
- [ ] (c) No box, com você no carro, a P2 aparece sozinha e **sem esmaecer**: confira se `PARADAS` e `PRÓX` batem com o que foi abastecido.
- [ ] Ao sair do pit road a P1 volta (sob amarela, a P2 fica até a verde). Sob amarela na pista a P2 aparece; na verde, a P1.
- [ ] Ctrl+Shift+P alterna as páginas a qualquer momento; a troca manual vale até o próximo gatilho automático.
- [ ] Depois do reabastecimento, a volta de box nova aparece no primeiro cruzamento da linha (não fica a do stint anterior).
- [ ] Troca de piloto (prova de equipe): fora do carro o overlay fica inativo e não troca de página; de volta ao carro, a volta de box é recalculada.
- [ ] Os símbolos `↓ ✓ ✗` aparecem certos (não como quadradinhos).

**Atualização da v3**
- [ ] Depois de trocar a v3 pela v3.1, posição, escala, opacidades e atalhos continuam os mesmos (o `settings.json` é migrado sozinho para o esquema 3, com cópia em `settings.json.bak`).

**Atualização da v2.1**
- [ ] Depois de trocar a v2.1 pela v3, posição, escala, opacidades e atalhos continuam os mesmos (o `settings.json` é migrado sozinho; o log tem "settings.json migrated from schema 1 to 2").

**Ocultar fora da pista** (marque de novo para este item)
- [ ] Entrar no pit lane ou na garagem: o overlay fica esmaecido e some uns 3 s depois; volta sozinho na pista.

## 11. Roteiro PERF-01 (impacto nos fps)

Meta: o app não pode derrubar o desempenho do iRacing (fps médio ≥ 99,5% do fps sem o app, 1% low ≥ 99%, sem mais quadros > 2× o frametime médio). São 6 rodadas de 5 min: 3 **sem** o app e 3 **com** o app.

### 11.1 Preparar (uma vez)

1. Descompacte o **zip normal** (`FuelPace-<versão>-win-x64.zip`, **sem** `-debug`) numa pasta própria, por exemplo `C:\FuelPacePerf`. O modo debug grava a telemetria e registra muito mais, e não é o que se mede. Atenção: o `fuelpace-windows` baixado do GitHub traz os dois zips dentro de `out\`. O `presentmon.ps1` fica **dentro** do zip do app, não na pasta do download.
2. Baixe o PresentMon em https://github.com/GameTechDev/PresentMon/releases: o arquivo `PresentMon-<versão>-x64.exe` (a versão de console, não o instalador). **Coloque o exe na mesma pasta** (`C:\FuelPacePerf`). O script acha sozinho qualquer `PresentMon*.exe` nessa pasta (ou em Downloads).
3. Rode o `FuelPace.Agent.exe` dessa pasta e confira que o ponteiro sobre o ícone da bandeja mostra `FuelPace <versão>` **sem** "(debug)". Em Configurações, desmarque **Ocultar fora da pista** (seção 3a).

A pasta fica assim:

```
C:\FuelPacePerf\
  FuelPace.Agent.exe
  FuelPace.Replay.exe
  presentmon.ps1
  PresentMon-2.6.0-x64.exe
  ...
```

### 11.2 Abrir o PowerShell como administrador

Menu Iniciar › digite `powershell` › botão direito em **Windows PowerShell** › **Executar como administrador**. Nele, vá para a pasta (copie e cole):

```
cd C:\FuelPacePerf
```

### 11.3 Medir

Mesmo carro, pista e clima, numa sessão **com limite de voltas ou de tempo** (treino offline com tempo ou corrida contra a IA; **não** replay nem Test Drive), iRacing em 120 fps, em janela sem borda. Com o carro **já na pista**, cole o comando e continue pilotando; ele para sozinho depois de 5 min e diz `Pronto: <arquivo>.csv`.

- Rodada **sem** o app: feche o Agent antes (Bandeja › Sair) e use

  ```
  powershell -ExecutionPolicy Bypass -File .\presentmon.ps1 -Label sem
  ```

- Rodada **com** o app: abra o Agent (`FuelPace.Agent.exe`), confira o overlay na tela e use

  ```
  powershell -ExecutionPolicy Bypass -File .\presentmon.ps1 -Label com
  ```

  Se o overlay sumir durante a rodada, ela não vale.

Repita até ter 3 de cada. Os CSVs ficam em `%APPDATA%\FuelPace\perf\` e entram no pacote de diagnóstico.

Por que esse comando e não só `presentmon.ps1`: o PowerShell só roda um script da pasta atual com `.\` na frente, e o Windows bloqueia scripts por padrão. O `-ExecutionPolicy Bypass` libera **só esta execução**, sem mudar nada no sistema. Se o PresentMon estiver em outra pasta, acrescente `-PresentMon "C:\caminho\PresentMon-2.6.0-x64.exe"`.

### 11.4 Comparar

Cada par (um `com` e um `sem`):

```
.\FuelPace.Replay.exe presentmon "$env:APPDATA\FuelPace\perf\com-AAAAMMDD-HHMMSS.csv" "$env:APPDATA\FuelPace\perf\sem-AAAAMMDD-HHMMSS.csv"
```

A última linha diz `PERF-01: APROVADO` ou `REPROVADO`. Ou simplesmente gere o pacote de diagnóstico (seção 8) e mande: ele leva os CSVs. Anote que o zip medido foi o normal.

## 12. Testar sem o iRacing (FakeSim, só no zip debug)

**Feche o iRacing antes.** O FakeSim usa a mesma memória compartilhada do iRacing; com o iRacing aberto ele se recusa a rodar (mensagem "already exists… close iRacing first", código de saída 2) e não escreve nada. Também não abra o iRacing com o FakeSim rodando. Entre duas execuções do FakeSim, espere uns 3 s (o Agent precisa perceber que o anterior saiu).

Com o Agent aberto (ou abra depois), em outro terminal na pasta do app:

`.\FuelPace.FakeSim.exe --synthetic-race 20 --speed 1`

Simula uma corrida de 20 voltas com 20 carros. Outras opções: `--speed 10|max`, `--loop`, `--cars N`, `--disconnect-after <s>` (testa a reconexão) ou um arquivo `.ibt` no lugar de `--synthetic-race`.

## 13. O overlay não aparece

Vá na ordem:

1. **O Agent está aberto?** O ícone está na bandeja (talvez escondido na setinha `^`) e o ponteiro sobre ele mostra `FuelPace <versão>` ou `FuelPace (debug) <versão>`.
2. **Ocultar fora da pista** (seção 3a): sem o iRacing, na garagem, no pit, em replay ou em Test Drive o overlay some. Aperte **Ctrl+Shift+F**: no modo edição ele sempre aparece (aperte de novo para travar).
3. **Ocultado pelo atalho?** **Ctrl+Shift+H** (ou Bandeja › Mostrar/ocultar overlay) alterna.
4. **Tela cheia exclusiva:** se a bandeja avisou "tela cheia exclusiva" (ou a faixa de aviso no topo do Settings), mude o iRacing para janela sem borda.
5. **Outro monitor:** confira **Overlay e cálculo › Monitor**.
6. **Backend de desenho:** **Configurações › Diagnóstico** mostra o **BACKEND DO OVERLAY** (`composition` ou `layered`). Se o overlay continua invisível com o modo edição ligado: feche o Agent (Bandeja › Sair), abra `%APPDATA%\FuelPace\settings.json` no Bloco de Notas e, dentro de `"overlay": { … }`, troque o valor de `"renderBackend"` por `"layered"` (exatamente assim, minúsculo e entre aspas: `"renderBackend": "layered"`). Se o arquivo não existir (nenhuma configuração foi mudada ainda), crie-o só com `{ "overlay": { "renderBackend": "layered" } }`. Salve e abra o Agent de novo; o Diagnóstico deve mostrar `layered`. Um valor escrito errado volta para `"auto"` sem apagar o resto das configurações.
7. **Log:** `%APPDATA%\FuelPace\logs\fuelpace-AAAAMMDD-N.jsonl` (Configurações › Diagnóstico › **Abrir pasta de logs**, ou Bandeja › Abrir pasta de logs no modo debug). Gere o pacote (seção 8) e mande junto com o que você viu.
