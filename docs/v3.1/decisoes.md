# PRD v3.1: decisões (contexto → escolha → motivo)

Na Onda 1 cada frente registrou as suas em `docs/v3.1/decisoes-<frente>.md` (A, B, C, D, E) para não haver conflito de
merge; a integração (Onda 2) juntou tudo aqui, uma seção por frente, e apagou os arquivos por frente.

## Decisões de projeto (do plano, vinculantes)

- **DP1 · Engine:** `StrategyInput.LapsRemainingOverride` (double, NaN = nenhum). Quando não é NaN, `LapsRemaining` devolve esse valor (depois do teste de `IFinished`) em vez da conta auto/stint. Não é fórmula nova: é o "L_rest escolhido pelo planejador" do PRD §4.3. Um modo stint manual configurado (`cfg.Mode == Stint`) tem prioridade: o modo com paradas não liga.
- **DP2 · Duas chamadas do engine por execução de estratégia** (só com CFG-V31-01 automático e `cfg.Mode == Auto`): (1) até a bandeirada, com uma `SignalHysteresis` nova e o `_lapsHold` real → estado bruto até a bandeirada e `Lr`; (2) a exibida, com `_hysteresis` real e uma **cópia** do `_lapsHold` pós-chamada 1, e com `LapsRemainingOverride = Lr_stint` no modo com paradas. Com CFG-V31-01 desligado, só a chamada atual (caminho v3 idêntico).
- **DP3 · MÉD do planejador** (PRD §4.2): stint atual com ≥ 2 voltas válidas → média do stint; senão a do stint anterior desta sessão; senão `baseline.FuelMeanL`. Exposto em `Stops.PlanMeanL`. No modo com paradas o `dá` da P1 usa esse mesmo valor, para `dá` e `box em` concordarem.
- **DP4 · No pit road** com o piloto no carro, a P2 aparece normal (não esmaecida) mesmo com o engine INATIVO, para conferir `PARADAS` e `PRÓX` no box (V31-13c). O `RaceOutlook` usa o `Lr` da última execução fora do INATIVO. Fora do carro (garagem, espectador): tudo INATIVO, como hoje. (Confirmado pelo Allan em 2026-11-29.)
- **DP5 · Comandos ±1 / auto** vão da UI para o pipeline como pedidos (`TelemetryPipeline.RequestStintAdjust(int delta)`, `RequestStintAuto()`), aplicados na próxima execução de estratégia, como os pedidos de captura. A página é estado da UI (`PageController`), não do pipeline.
- **DP6 · Volante:** DirectInput via `Vortice.DirectInput` (mesma versão 3.8.3 dos outros pacotes Vortice), `Background | NonExclusive`, thread própria a 60 Hz, detecção de borda (solto → apertado). Se o pacote não existir nessa versão, use a mais próxima da família 3.x e registre. "Aprender" no Settings: mensagem IPC `LearnButton(command)` → o Agent responde `ButtonLearned(command, deviceGuid, button)` ou `ButtonLearnTimeout(command)` após 10 s.
- **DP7 · Pílula `MÁX`:** dura 2 s de `SessionTime`; `BOX ↓`: até o próximo cruzamento da linha.

## Onda 0 (contratos)

- `new StrategyInput { … }` sem o campo novo daria `LapsRemainingOverride = 0` (não NaN) e todo L_rest viraria 0 (INATIVO) → `StrategyInput` ganha um construtor sem parâmetros explícito e o campo nasce NaN → os testes e as prévias que montam a entrada continuam iguais; o pipeline ainda preenche NaN explicitamente.
- `GlanceView.LapsPossible/LapsRemaining` viram `float` com NaN = "—" → o builder escreve NaN onde escrevia −1 e ainda os mesmos inteiros da v3; o `GlanceLayout` trata NaN **ou negativo** como "—" e escreve o inteiro → texto idêntico ao de hoje até a frente B pôr o decimal.
- O `OverlayState.Stops` sai do engine em `default` (o engine não o toca; a prévia `inativo` compara o `OverlayState` inteiro) → o pipeline o preenche depois do planejador e do `RaceOutlook`.
- Pipeline (Onda 0) → uma chamada do engine, como hoje; o planejador roda depois dela com `FlagRawState = ShownState = s.State`, e o `RaceOutlook` recebe `LapsToFlag = s.LapsRemaining`; os pontos que a frente A reorganiza (DP2, DP3, reabastecimento, cruzamento da linha, largada, histórico de stints, tanque livre na volta X) estão marcados com "front A" no `RunStrategy`.
- Pedidos de stint (DP5) → `Interlocked` em dois campos: `RequestStintAdjust` soma; `RequestStintAuto` zera a soma e marca "auto"; a execução de estratégia aplica "auto" e depois a soma (um ±1 pedido depois do "auto" sobrevive). Leitura para testes: `internal TelemetryPipeline.PendingStintRequests` (o Core agora tem `InternalsVisibleTo` para `FuelPace.App.Tests`, para os testes do `AgentHost` da frente C).
- `OverlayStatePublisher` → ganha `Publish(in OverlayState, in GlanceView, in RaceView)` e `ReadRaceView()`; a versão anda quando qualquer das duas views muda (PRD §10); o `Publish` de dois argumentos mantém a última `RaceView`.
- Tanque utilizável `U` → `cap − res`, com `cap` = `StopsConfig.TankOverrideL` quando não é NaN, senão `SessionInfo.TankCapacityL`; NaN quando o tanque é desconhecido ou `cap ≤ res` (Review Focus 4).
- `PitLearner` → `Update` a cada quadro com o tempo médio de volta do stint (senão o da baseline); `TryTake` verdadeiro enfileira `ProfileStore.UpdateLearned(key, …)` (na integração: a sobrecarga com `SessionInfo`) no I/O (closure só nesse caso, raro), e o documento que ele devolve entra no contexto da sessão como o de uma captura salva (`InstallSavedProfile`), para o planejador ver os valores sem recarregar; ganha `Reset()` chamado com o histórico (sessão nova). `PlannerInput.PitEntryPct` e `OutlookInput.PitLossS` já leem o perfil.
- Atalhos novos com texto que o `Hotkey.TryParse` ainda não entende (`Ctrl+Shift+Up/Down`) → só uma linha de log (`input`, info); não entram em `HotkeyFailures` nem no aviso da bandeja → até a frente D estender o parser, o piloto não vê "atalho em uso" por um atalho que nunca foi tentado. **Removido na integração:** com as setas no parser, os quatro atalhos novos são registrados como os outros (ver "Integração").
- `AppSettings` com `List<WheelBindingSettings>` → a igualdade de record compararia a lista por referência (o host compara configurações; os testes comparam loads) → `Equals`/`GetHashCode` próprios comparam as ligações item a item.
- `OverlayCommand` → `CamelCaseEnumConverter` no próprio enum → `"stintPlus"` no `settings.json` e no IPC.
- `ProfileDocument.PitEntryPct/PitLossSec` → `JsonIgnore(WhenWritingNull)` → um perfil sem valor aprendido continua sem esses campos no arquivo.
- `CurrentSchemaVersion = 3` → o load atual já "migra" um arquivo v2 (normaliza, grava 3); a migração própria v2 → v3 é da frente D.

## Decisões do Allan (2026-11-29/30)

Respostas às perguntas e aos pontos de revisão; também registradas no PRD (`docs/PRD-v3.1-paradas.md`) como *(decisão do Allan)*.

- **DP4 · P2 no pit road** → aparece normal (sem esmaecer, sem auto-hide) mesmo com o engine INATIVO, **só com o piloto no carro** (`StopsState.InCar`); fora do carro tudo INATIVO e o pit road do colega não troca a página.
- **F4 a 12 px** (revisão da frente B) → a fonte fica em 12 px e os textos encurtam: modo corrida `{COMB} L·{N.N} v·falta {N.N}`; PIT em duas linhas (`{COMB} L·{N.N} v` / `falta {N.N}`); modo com paradas `{COMB} L · [BOX] em {N.N}`, sem `dá`.
- **Último stint** (pergunta A1) → `box em` nunca passa de `faltam`: `Lr_stint` limitado ao `Lr` até a bandeirada; o `X` fica.
- **±1 na volta de saída** (pergunta A2 e revisão da frente A) → congela o `X` como manual até o "auto"; o cruzamento da linha não o recalcula. Conferir em pista (V31-13).
- **Saída do pit road sob caution** (pergunta da frente C) → a P2 fica até a verde.

## Frente A · estratégia (planejador, outlook, pipeline)

- `TargetIsEstimate` ("~") no modo com paradas → o engine só marca `~` com `LapsRemainingOverride` NaN → o `~` diz "o alvo vem do ritmo congelado do líder"; com o `Lr_stint` do planejador isso não vale. É uma flag de exibição, não fórmula (nota da frente A no plano).
- `ShownState` do `PlannerInput` → é o estado exibido da chamada 2 **com o X da execução anterior** (o pipeline faz a chamada 2 em cópias da histerese e do `_lapsHold` antes do planejador) → assim a queda do V31-7 acontece na mesma execução em que o painel iria para NÃO FACTÍVEL e o modo com paradas nunca publica `PIT`.
- Plano novo (troca de modo, X por ±1, pela linha, pelo auto ou pela queda do V31-7) → a histerese da chamada exibida volta ao início (`_hysteresis = default`) e a chamada 2 é refeita → um alvo novo não é ruído: o +1 mostra VERMELHO na hora (V31-2) e a entrada no modo com paradas mostra AZUL na hora (V31-5), sem 1,5 s de `PIT` herdado do modo corrida.
- Volta de saída depois de parada com reabastecimento → até o primeiro cruzamento da linha (que fixa o X, §4.3), o X segue o valor automático provisório → senão o X do stint anterior sobreviveria à volta de saída e o chip mostraria `BOX esta volta` logo depois da parada (Review Focus 1).
- X que já passou sem parada (`Lr_stint ≤ 0`, fora do INATIVO) → X volta ao automático → o X não pode ficar atrás do carro (o engine ficaria INATIVO com `L_rest ≤ 0`).
- Enquanto INATIVO (pit road, fora do carro) → o X não muda e os comandos ±1/auto são descartados → o que foi pedido com o painel esmaecido não dispara depois.
- Comandos com o planejador desligado (CFG-V31-01 desligado, modo stint manual, tanque desconhecido) ou em modo corrida → descartados na mesma execução → um ±1 pedido enquanto não havia X nunca dispara depois (nota da frente A).
- Histerese de modo (§4.1) → conta a distância `Lap + LapDistPct` desde a primeira execução que pede o outro modo; estado sem cor (INATIVO, sem baseline, sem alvo) zera a contagem e mantém o modo → é a "volta completa" do PRD sem depender do tempo; um pit stop não confirma troca.
- `+1` → um passo por vez (um `+2` aplica dois `+1`); o aceite compara `round2((C − res)/(Lr_stint + 1)) ≥ round2(lim)` em `decimal` (V31-R3) → recusado: `MÁX` por 2 s de `SessionTime` (DP7) e os passos seguintes param.
- `−1` → nunca abaixo da primeira volta de box ainda à frente (esta volta antes da entrada do pit, senão a próxima) → sem `Lr_stint` negativo.
- Queda do V31-7 → o maior X **abaixo** do atual com alvo factível; se nenhum é, a próxima entrada de pit → `BOX ↓` até o próximo cruzamento (DP7); `BoxLapManual` volta a falso (a queda é automática).
- `+1 v −{d}` (`PlusOneSaveL`) → `max(0, ref − (C − res)/(Lr_stint + 1))`, NaN fora do modo com paradas ou quando o alvo +1 não é factível → uma "economia" negativa não tem sentido: o ritmo atual já estica o stint.
- `CostS` do "vale a pena?" → `−b × (MÉD − ALVO_{P−1}) × Lr` → o `b` do repositório é a inclinação do tempo de volta sobre o consumo (s/L, negativa), a mesma que o engine usa como `−B × economia`; com o sinal literal do PRD o custo sairia negativo.
- `GainS`/`CostS` → só com `−1 PARADA` factível (✓) e com `fuelVsTime` e `pitLoss` → o PRD §6.2 mostra a linha só com ✓.
- `P = 0` → janela −1/−1, `WindowOpen` falso e `Next = None` → sem parada a janela não existe; a P2 mostra `SEM PARADA · sobra`.
- Pílulas `JANELA`, `PIT? AMARELA` e `+1 PARADA` → só no modo com paradas e com `P ≥ 1`; `+1 PARADA` quando `Lr_stint < WindowOpensIn` (o mesmo inteiro que a P2 mostra) e a janela ainda não abriu; `PIT? AMARELA` vem junto com `JANELA` → o PRD §5 as lista no modo com paradas.
- MÉD do histórico (§6.4) e do stint anterior (DP3) → média de **todas** as voltas válidas do stint (não só a janela móvel), com pelo menos 2 voltas válidas (a regra do `MeanFuelL`); o stint é o do `StintTracker` (pit exit ou reabastecimento) → um stint de drive-through com menos de 2 voltas válidas não substitui o anterior.
- Reabastecimento na parada → `FuelLevel` acima do menor valor desde a entrada no pit road (> 0,05 L), lido só com o piloto no carro; voltar ao carro conta como reabastecimento → numa troca de piloto o tanque pode voltar cheio ou não, mas o X anterior não vale mais (Review Focus 1).
- Cruzamento da linha → `Lap` maior que o do último quadro no carro, guardado até a próxima execução de estratégia → um salto de `Lap` na volta ao carro conta como cruzamento, mas acontece no pit road (INATIVO) e não fixa o X.
- Largada (`RaceStart`) → sessão de corrida com `SessionState` passando de 1–3 para 4 → é a bandeira verde; no meio da prova não dispara.
- DP4 → `Lr`, `lim` e `~` da última execução fora do INATIVO; com o piloto no pit road (`OnPitRoad` ou `PlayerCarInPitStall`, `IsOnTrack`, sem replay, sessão 4/5) o `RaceOutlook` usa esse `Lr` e o combustível do momento; fora do carro, `Lr` NaN (tudo `—`).
- Modo stint manual (`cfg.Mode == Stint`) → além da chamada exibida (idêntica à v3), uma chamada até a bandeirada com a config em `Auto` e histerese nova, só para o `Lr` da P2 → senão a P2 contaria até o fim do stint manual; a chamada exibida fica intocada (a conta de stint não usa o `_lapsHold`). A config auto é recriada só quando a config muda (sem alocação por execução).
- `FreeTankAtBoxL` → `cap − max(0, C − Lr_stint × MÉD)`; NaN fora do modo com paradas (splash sem limite) → combustível negativo na volta X não aumenta o espaço livre.
- `SaveLearned` → o `io.Enqueue(() => …)` foi para `EnqueueLearned`, chamado depois dos testes de nulo → um lambda que captura parâmetros aloca a closure na entrada do método (72 B por parada aprendida sem store; achado da frente E).
- Testes de pipeline → `StopsPipelineTests` alimenta `TelemetryPipeline.Tick` direto com quadros do `LapSim` a 20 Hz (sem .ibt) e uma baseline de ritmo 20 s → o `Rig` de `TelemetryPipelineTests` é privado e o .ibt deixaria as provas longas lentas; a fiação (detector, stint, estratégia) é a mesma.

### Rodada de correção 1

- ±1 na volta de saída de uma parada com reabastecimento → o X vira do piloto (`BoxLapManual`): nem o valor provisório nem o cruzamento que fecha a volta de saída o sobrescrevem; só o `auto` devolve o automático; o `MÁX` vale como sempre → decisão do revisor (antes o +1 durava 100 ms e o chip piscava).
- Histerese do estado exibido → só volta ao início numa mudança de plano de verdade (`StintPlanner.NewPlan`: modo, ±1, auto, a linha fixando o X, X que passou, queda do V31-7); o X provisório da volta de saída recalcula a chamada 2 com a histerese real → a regra anti-piscar da v2.1 continua valendo nessa volta.
- Troca de piloto → ao ver o piloto fora do carro, o pipeline esquece o `Lr`, o `lim` e o `~` da P2 (DP4) → na volta ao carro, no pit road, a P2 mostra `—` até a primeira execução na pista, em vez de um `Lr` de antes da troca.
- Último stint (decisão do Allan) → `Lr_stint` nunca passa do `Lr` até a bandeirada; o X fica onde está. O teto vale no valor publicado (`box em ≤ faltam`), no `L_rest` do engine (chamada 2 e a de prova), no aceite do +1 (recusado com `MÁX` quando a volta nova passaria da bandeirada), no `+1 v` (some) e na queda do V31-7 (julga o `Lr_stint` com teto). Feito no planejador, com `PlannerInput.LapsToFlag` (o `Lr` da chamada 1; no pit road, o do DP4) → testável no planejador puro e o mesmo valor que a P2 mostra.
- `RaceStart` → mantido (contrato) e documentado como inalcançável hoje: antes da verde o engine está INATIVO, o planejador ainda está no modo corrida e só entra no modo com paradas (escolhendo o X) uma volta depois (V31-5).
- Modo stint manual → a chamada até a bandeirada usa o `_lapsHold` real, então ele avança também no modo stint → inofensivo (a conta de stint não o usa, e ao voltar ao automático ele é o que o automático teria); é a única diferença em relação ao caminho da v3.
- `StopsState.InCar` → `f.IsOnTrack && !f.IsReplayPlaying`, preenchido ao lado de `OnPitRoad`/`Caution` (pedido da frente C).

## Frente B · display, layouts e preview

- Compacto e inativo → continuam com laps inteiras (`dá 25 v`) → o PRD §3 só fala do F4 completo e os mocks v3 do compacto não mudam; os minutos usam o piso inteiro.
- F4 com decimais não cabe a 12 px com `dá` e `faltam` (valores mais largos `100.0 L · dá 99.9 v · faltam 999.9`) → decisão do dono do produto, rodada de correção 1: a fonte fica em 12 px (sem tamanho intermediário nem fallback) e os textos encurtam → modo corrida: `{COMB} L·{N.N} v·falta {N.N}` (sem `dá`, sem espaços ao redor dos pontos, `falta` em vez de `faltam`; `stint {N.N}` no lugar de `falta` no modo stint); PIT: linha 1 `{COMB} L·{N.N} v`, linha 2 `falta {N.N}`; modo com paradas: sem `dá`, `{COMB} L · [BOX] em {N.N}` (e `[BOX esta volta]` no vermelho) com ATÉ/ALVO à direita → o maior valor `100.0 L·99.9 v·falta 999.9` com `~2.30` cabe em 12 px; o chip (retângulo incluído) é testado com `999.9 L`.
- `RaceView.MinusOnePct` → o `RaceOutlook.MinusOnePct` é a economia positiva da fórmula do PRD §6.2; a view guarda o negativo (`−8`) → mesma convenção do complemento vermelho. `+x%` se o alvo for maior que a MÉD.
- `sobra x L` (P = 0) → arredondado a 0.1 mais próximo, não negativo → concorda com o `OK FOLGA` da P1.
- Janela aberta → `WindowOpen` do outlook, ou `WindowOpensIn == 0` ou < −1 (o −1 é "desconhecido") → o contrato não separa "aberta com X ≤ 0" de "sem dado".
- L2 "vale a pena?" → desenhada só se couber (9 px, à esquerda da marca) → o painel tem 4 linhas fixas e 300 px.
- P2 pill → sem a bolinha vermelha → a bolinha é a do REC; o mock com `●` ficaria ambíguo.
- L3 e L4 em runs (`JANELA` + `7–25 v`, `PRÓX:` + `CHEIO`) → rótulo pequeno + valor mono, como o F3; a linha aberta encolhe se não couber.
- RaceLayout sem cromo de edição → o modo edição mostra a P1.
- Previews v3 regenerados (`docs/v3/preview`) → os decimais mudam o F4; `Committed_previews_match_the_generator` exige.
- `TargetIsEstimate` no modo com paradas (concern da Onda 0) → não tratado no builder; segue o motor.
- Vocabulário (integração) → o compacto e o inativo mantêm `dá N v` em voltas inteiras; a P2 usa `faltam` (`faltam 652 L`); o F4 usa `N.N v·falta N.N` (modo corrida) e `[BOX] em N.N` (modo com paradas) → cada painel tem o espaço que tem; as palavras longas ficam onde cabem.

## Frente C · comandos, página e volante

- Gatilhos automáticos da página → bordas (entrou/saiu do pit road, caution começou/verde), registradas mesmo com a regra desligada; ligar a regra depois não é uma borda → "a troca manual vale até o próximo gatilho" (§7.1) só faz sentido com bordas; ligar um toggle não deve trocar a página sozinho.
- Saída do pit road com caution ainda ativa → a P2 fica até a verde (com a regra da caution ligada) → **decisão do Allan** (rodada de correção 1); antes seguia a regra literal "sair do pit road → P1".
- Entrada no pit road e verde no mesmo render → fica na P2 ("no pit road vence"); a verde no pit road espera a saída (com a regra do pit ligada) → simétrico à decisão acima; a ordem de duas bordas no mesmo render deixa de importar.
- "Piloto no carro" → `StopsState.InCar = IsOnTrack && !IsReplayPlaying`, preenchido pelo pipeline → numa prova de equipe o `OnPitRoad` pode seguir o carro do colega no box; sem esse campo a P2 apareceria sem esmaecer e sem auto-hide por cima da visão de espectador (revisão, rodada 1).
- P2 escolhida com o piloto fora do carro (garagem, espectador, colega pilotando, replay, sem sim) ou INATIVO fora do pit road → desenha a P1 inativa, e o pit road/caution fora do carro não são gatilhos da página → DP4: "fora do carro: tudo INATIVO, como hoje"; a `RaceView` não tem estado inativo para esmaecer.
- P2 no pit road (INATIVO com o piloto no carro) → desenhada pelo `RaceLayout` com as opções do usuário, sem esmaecer, e o auto-hide não a esconde (o tempo inativo conta como zero só para a P2) → DP4 confirmado pelo Allan; a P1 no pit road continua esmaecida e some após 3 s, como na v3.
- Modo de edição com a P2 escolhida → mostra a P1 → o cromo de edição (alças, texto "arraste…") e o `ScaleFromUserResize` pertencem ao `GlanceLayout`; posicionar a P1 posiciona as duas.
- Posicionamento com a P2 na tela → `OverlayPlacement.Resolve` recebe o tamanho medido da página na tela (o `RaceLayout` também mede) → a janela tem o tamanho da lista desenhada; com o esqueleto do `RaceLayout` (lista vazia) o tamanho é 0 até a frente B.
- A `RaceView` desenhada → reconstruída no thread de UI a partir de `Overlay.Read()` com `RaceViewBuilder.Build`, como a `GlanceView` → nota da frente; cobre o estado sem sim e é o mesmo builder sem alocação.
- `OnPitRoad`/`Caution` mudam sem mudar nenhuma view (o dirty flag não andaria) → o thread de telemetria compara os dois bits uma vez por publicação (`PublishCount`) e pede um render (`InvalidateOptions`) quando mudam → sem isso uma caution que não muda a P1 nem a P2 não trocaria a página; `OverlayStatePublisher` e `RenderScheduler` não são desta frente.
- Comandos do volante → postados no thread de UI e executados pelo mesmo `Execute` dos atalhos → V31-9: mesmo efeito por construção; a página é estado da UI (DP5).
- `CommandRouter` → dicionário reverso `WheelBinding → comando`, imutável; o host troca a instância (campo `volatile`) quando `WheelButtons` muda → o thread do volante lê sem trava e sem alocar.
- Ligação para `None` ou valor fora do enum (255 de um arquivo editado) → ignorada pelo router; duas ligações para o mesmo comando → vale a primeira da lista (`TryAdd`) → defensivo até a frente D garantir uma por comando.
- `LearnButton` → exatamente uma resposta: `ButtonLearned(comando, guid, índice 0-based)` com o próximo botão, ou `ButtonLearnTimeout` após 10 s (relógio do host); um pedido novo substitui o pendente em silêncio (o substituído não recebe resposta) → regra do controlador a partir da UI da frente D.
- Cliente do Settings que desconecta com um "aprender" pendente → o pedido cai na hora (`IpcServerContext.Disconnected`) → senão os botões ligados ficariam mudos por até 10 s (revisão, rodada 1); o registro é removido com `Unregister` sob a trava, nunca `Dispose` (que esperaria o callback, que espera a trava).
- Encerramento → o host para de ouvir o volante logo no início do `Dispose`, mas só espera a thread do leitor depois do I/O drenar; no fim da sessão do Windows não espera (o fim do processo encerra a thread) → o orçamento de 3 s vai para a captura e o log (revisão, rodada 1).
- Botão apertado durante o "aprender" → é a resposta, não executa o comando ligado a ele → o piloto está configurando; um ±1 acidental mudaria o `X`.
- O Agent não grava a ligação aprendida → a janela Settings grava com o próximo `UpdateSettings` → DP6 só pede a resposta; um dono só para o `settings.json`.
- Leitor do volante sempre ligado (mesmo sem ligações) → o "aprender" precisa dele; o custo é um `Poll` + leitura de estado por dispositivo por passo.
- `IWheelButtons` no `AgentHost` → parâmetro opcional novo no fim do construtor (null = sem volante) → os chamadores existentes compilam; o host liga no `Start` e desliga no `Dispose`; uma falha ao iniciar é logada e o resto segue (Review Focus 5).
- `Vortice.DirectInput` → 3.8.3 existe no nuget.org → mesma versão dos outros pacotes Vortice (DP6).
- Dispositivos lidos → `DeviceClass.GameControl`, `AttachedOnly` (volantes, pedais, button boxes) → teclados e mouses não são botões do volante.
- Janela do `SetCooperativeLevel` → a janela de mensagens do Agent (oculta, de nível superior, do processo) → `Background | NonExclusive` pede uma janela de nível superior do processo; ela existe antes do host.
- Leitura → `Poll()` (sem exceção), `Acquire()` de novo se falhar, `GetCurrentJoystickState(ref JoystickState)` reaproveitando o mesmo objeto → o IL do Vortice 3.8.3 não aloca nesse caminho (conferido por reflexão); uma falha (exceção) só acontece com o dispositivo perdido.
- Redescoberta → lista os dispositivos no início e a cada `WM_DEVICECHANGE`/`DBT_DEVNODES_CHANGED` (a janela de mensagens do Agent é de nível superior e recebe o broadcast; o hook chama `DevicesChanged()`); fallback lento (600 passos, ~10 s) só enquanto um dispositivo ligado a um comando não está aberto ou a última enumeração falhou → a enumeração do DirectInput aloca e sonda todos os controles, então não roda num timer (revisão, rodada 1); um dispositivo perdido é descartado na leitura que falha e reaberto na varredura seguinte.
- Dispositivo conectado que não abre e não está ligado a nenhum comando → não reativa o fallback → não sondar os controles a cada 10 s por um aparelho que ninguém usa; o "aprender" lista de novo a cada mudança de dispositivo.
- Primeira leitura de um dispositivo aberto → só linha de base, sem eventos → um botão já segurado ao abrir (ou ao reconectar) não vira um aperto fantasma.
- Ritmo → prazo fixo de 1/60 s com `ManualResetEventSlim.Wait(ms)`; atrasado, não acumula rajada → "no máximo 60 Hz"; com a resolução padrão do timer do Windows (15,6 ms) fica perto de 32 Hz, ainda bem abaixo da duração de um aperto de polegar.
- Testes de comportamento do host → em `tests/FuelPace.App.Tests/Host/AgentHostCommandTests.cs` (classe própria, mesmo `HostRig`) → o `AgentHostTests.cs` já tem ~950 linhas.
- Atalhos dos comandos que não fazem parse → falha como qualquer outra (aviso na bandeja, `HotkeyFailures`), exceto um texto padrão que o parser deste build não lê (as setas antes da frente D) → regra do controlador; a exceção só existe para a suíte desta frente ficar verde sem o parser da D e nunca é tomada depois do merge (o `Normalize` só deixa textos que fazem parse). **Removida na integração.**

## Frente D · configurações e Settings

- Migração v2 → v3: o brief pede o arquivo antigo em `.bak`, mas a v3 não fazia cópia → `SettingsStore.Load` copia `settings.json` para `settings.json.bak` (sobrescrevendo) antes de gravar a versão nova, em qualquer migração (v1 ou v2) → o piloto pode voltar atrás; a cópia está dentro do mesmo `try` da gravação, então falha de E/S não impede carregar.
- Limites do chip BOX: faixa 0,5–10 e âmbar > vermelho → se o âmbar não for maior que o vermelho, o vermelho fica e o âmbar sobe 0,5 (no teto, o vermelho desce para 9,5) → mantém o valor que o piloto mais provavelmente quer ver e a normalização é idempotente. NaN cai em 3/1.
- Margem do splash 0–5 (NaN → 1); tanque manual 1–500 (NaN → 100); enums inválidos → padrão (Auto).
- `WheelButtons`: um por comando (vale o último da lista, o aprendido por último); descarta comando `None` ou indefinido, dispositivo `Guid.Empty` e botão negativo → um vínculo assim nunca poderia disparar.
- `Hotkey.TryParse` aceita `Left`, `Up`, `Right`, `Down` (VK 0x25–0x28, sem diferenciar maiúsculas); `ToString` imprime o nome → os atalhos padrão `Ctrl+Shift+Up/Down` precisam registrar. `Ctrl+Shift+P` e `Ctrl+Shift+0` já eram aceitos.
- Número do botão mostrado no Settings: índice + 1 ("Botão 4" = índice 3) → é a numeração do painel de controles de jogo do Windows e do iRacing; o `settings.json` guarda o índice DirectInput (base 0). Mostra também os 8 primeiros hex do GUID, já que o IPC não traz o nome do dispositivo.
- Mesmo botão físico em dois comandos → o aprendido agora ganha e o vínculo do outro comando é removido, com nota na linha ("Este botão estava em «…» e foi movido para cá.") → o `CommandRouter` mapeia um botão para um comando.
- Páginas novas ("Provas com paradas", "Botões") não reaproveitam o `OverlayViewModel` (o `UpdateSettings` leva o `AppSettings` inteiro): uma base `SettingsSectionViewModel` repete a regra dele (debounce de 300 ms, construir sobre o último confirmado, eco x mudança de fora, nova tentativa em "configurações ainda não puderam ser lidas"), sem a re-aplicação de edição feita offline → o que o piloto escreve sem Agent é descartado quando o snapshot chega (o Overlay guarda).
- Validação de atalhos da página "Botões": compara os quatro entre si e com os três confirmados da página Overlay; a página Overlay não conhece os quatro novos (não é desta frente) → um duplicado entre as páginas só é barrado pelo lado novo.
- Estado "aprender botão": só um comando espera por vez (o Agent escuta um); apertar "aprender" em outra linha encerra a espera da anterior; desconexão encerra a espera; resposta que ninguém pediu é ignorada.

## Frente E · aprendizado de pit

- `UpdateLearned(SessionInfo, ...)` cria o perfil quando não existe (como `AppendCapture`); a sobrecarga por chave não cria e devolve null → a chave só traz carro e pista, sem dados para `CarInfo`/`TrackInfo`.
- Chave `{car}__{track}` → `PathFor` divide no primeiro `__` → caminhos de carro do iRacing não têm `__`.
- Entrada do pit só conta quando o quadro anterior estava na pista e fora do pit road, sem reboque (`PlayerCarTowTime > 0`) e sem salto de `LapDistPct` > 0,1 → o início da sessão no pit, o reboque e o reset para os boxes não são entrada.
- Parada = volta em andamento quando `OnPitRoad` liga (volta de entrada, medida do cruzamento anterior da linha até o próximo) + volta seguinte (volta de saída) → vale com o pit antes ou depois da linha; a soma sempre cobre duas voltas completas com a parada dentro.
- Parada sem passar pelo box (`PlayerCarInPitStall` nunca ligou, ou seja, drive-through) → aprende a entrada, não a perda → a perda de um drive-through não é a de uma parada.
- Sem cruzamento da linha visto antes da entrada (primeira volta da conexão) ou `lapMeanS` desconhecido → sem perda nessa parada → não há como medir a volta de entrada.
- Perda negativa → descartada → só pode vir de média de volta fora de escala.
- Sair do carro (`IsOnTrack` falso), reboque ou salto durante a parada → descarta a perda daquela parada; a entrada já aprendida fica.
- Sem escrita no perfil de schema novo ou corrompido: `UpdateLearned` devolve null e registra, nunca lança.

- Reboque, reset ou saída do carro apagam o início da volta em andamento → a próxima entrada no pit antes de cruzar a linha aprende a entrada, mas não a perda (a volta incluiria o reboque).
- O box (`PlayerCarInPitStall`) vale em qualquer fase da parada → pit road que cruza a linha antes do box também dá a perda.

## Integração (Onda 2)

- `StopsState.InCar` declarado pelas frentes A e C (mesmo nome, tipo e expressão) → uma declaração (o comentário da C, mais completo) e uma atribuição no `RunStrategy` → nenhum comportamento muda.
- Aprendizado de pit → o pipeline chama `ProfileStore.UpdateLearned(ctx.Info, …)` (a sobrecarga que cria o perfil) em vez da de chave → a primeira sessão num carro/pista guarda a entrada do pit que aprendeu (teste `A_first_ever_session_creates_the_profile_with_the_learned_entry`). A closure continua só depois dos testes de nulo (zero alocação por quadro).
- Atalhos da v3.1 → a ponte da Onda 0 ("padrão que o parser não lê só vai para o log") saiu: os quatro atalhos passam pelo mesmo `Register` dos outros; um texto que não faz parse é uma falha de registro normal (aviso na bandeja, `HotkeyFailures`).
- `AgentHost.WatchPageTriggers` → ganhou o bit `InCar` → uma troca de piloto no box (pit road igual, `InCar` muda, nenhuma view muda) pedia render nenhum e a P2 ficava na tela; teste `A_driver_swap_on_pit_road_renders_without_any_view_change`.
- P2 no host → o `RaceLayout` da frente B substitui o esqueleto 0×0; o host o desenha com a pílula `P2` e sem esmaecer no pit road com o piloto no carro (conferido no mesmo teste e em `Page_2_follows_pit_road_and_is_drawn_normally_there`).
- Prévia nova `docs/v3.1/preview/p1-stint-box-vermelho.svg` (`Lr_stint = 1,0`, `C = 3,0`, chip vermelho `BOX esta volta`) → o chip vermelho não tinha prévia.
- Replay (`tools/FuelPace.Replay`) → sem `--capture` o pipeline não recebe o `ProfileStore`: o `PitLearner` gravava (e, com a sobrecarga nova, criava) perfis a partir de um replay comum, contra a promessa "read only" do uso; com `--capture` grava como antes. Ganhou `--stops auto|off` (padrão `auto`, o do app) e uma linha `PARADAS … box em …` só no modo com paradas → `--stops off` reproduz a saída da v3 linha a linha (regressão da Task 6). Escolha conservadora: nada do usuário é escrito por uma ferramenta de leitura.

## Revisão final

- Alvo no fim da volta do box → `usable / Lr_stint` explode quando Lr_stint → 0 (e fica negativo abaixo da reserva) → com `C − reserva ≤ 0` ou `|A| > 99,99` (ou não finito) o `GlanceViewBuilder` publica `Target = NaN` (a barra some junto) e a tela mostra "—", também no "alvo" cinza do PIT; só exibição, o motor não muda; PIT FALTAM fica como está.
- P2 no pit road sem esmaecer nem esconder (DP4) → só vale com `Stops.Outlook.Available`; em treino e no resfriamento pós-corrida (sem Lr) o host volta à P1 inativa, que o auto-hide esconde como na v3 → antes a P2 de "—" ficava na tela para sempre.
- Pílula `PIT? AMARELA` → uma bandeira amarela troca para a P2 e o `RaceLayout` só desenhava `P2` → a P2 também desenha `JANELA` e `PIT? AMARELA` à esquerda de `P2` (`RaceView.Pills`, as mesmas pílulas de Stops da P1, só no modo com paradas, mesmo estilo); sem alocação.
- Atalho de alternar página no modo de edição → a P1 é o que se posiciona e a página escondida virava sem ninguém ver → `TogglePage` é ignorado com `_editMode`.

## Depois da revisão final

- Perda no pit na P2 (pedido do Allan, 2026-12-01: "não precisa ser grande nem destacado") → etiqueta `PARADA +35 s` à esquerda da linha das pílulas, cinza, 10 px, peso normal → as quatro linhas não têm espaço (com 4 stints a L4 já ocupa a largura) e a linha das pílulas tem a esquerda livre; `PARADA` e não `PIT` para não confundir com a pílula `PIT? AMARELA`. Mostra a perda do perfil mesmo sem o resto do outlook (é um dado do carro/pista, não da prova); `RaceOutlook.PitLossS` só repassa o valor. Prévia `p2-prova.svg` com `+35 s`.
- Previsão da próxima parada (Allan, 2026-12-01, escolheu "Previsão da próxima") → o `PitLearner` mede o tempo no box (`PlayerCarInPitStall` com o piloto no carro) e o tempo abastecendo (do quadro antes do primeiro aumento de `FuelLevel` até o último) → aprende `pitLaneLossSec = loss − box`, `pitServiceSec = box − abastecendo` (médias por parada) e `refuelRateLps` (litros ÷ segundos, de todos os abastecimentos) → a P2 mostra `PARADA ~+52 s · box 32 s`; os litros são o `PRÓX` do splash ou, com `CHEIO`, o espaço livre estimado na volta `X`. Escolhas: a vazão é do carro, então aprende até de parada com reboque na in-lap; pneus entram no `service` médio (não sabemos se a próxima troca pneus: custo, previsão errada pelo tempo de pneus quando a estratégia muda); o "vale a pena?" passa a ganhar `lane + service`, não a perda inteira (o combustível entra do mesmo jeito). Sem os três valores ou sem próxima parada, a etiqueta volta à perda medida `PARADA +35 s`. `UpdateLearned` e `TryTake` passaram a receber/entregar um `LearnedPit` em vez de dois `double?`.

## Feedback 2026-12-19

- `FOLGA` no modo com paradas lida como "até a bandeirada" (3 h em Monza) → rótulo `FOLGA` / `ATÉ O BOX` e a linha `FIM: FALTAM 5.4 L` com uma parada restante → linha própria porque o chip `[BOX] em` já estava na tela e não foi notado; duas linhas no rótulo porque em uma só não cabe ao lado do `+1 v`. Com duas ou mais paradas a linha não aparece (o número seria grande e a P2 já o mostra).
- Entrada do pit → só vale depois de mais de 0,1 volta dirigida fora do pit road desde que o carro foi colocado na pista → ao entrar no carro, `LapDistPct` vai de 0 à posição do box, um salto que pode ficar abaixo do limite de teleporte.
- Entradas já salvas → o perfil ganha `pitEntryRule`; sem ele, `pitEntryPct` é descartado ao carregar → não dá para saber quais estão erradas; até a próxima parada o planejador usa a linha de chegada (erro de ~0,02 volta em Monza).
- Evento `LapPlan` (nível info) → na linha e no meio da volta, com a folga, a volta de box e o que falta até a bandeirada → sem debug o pacote não dizia que número estava na tela.

## Feedback 2026-12-22

Corrida de 1 h em Daytona Road (BMW M8 GTE, tanque de 46 L, 35 voltas); spec `docs/superpowers/specs/2026-12-22-paradas-daytona-design.md`, relato em `docs/feedback/2026-12-22.md`.

- **Limite factível pela corrida** (D1) → `min(MÉD_baseline × (1 − s), mín_baseline, MÉD_corrida × (1 − s))`, com a média do stint a partir de 3 voltas válidas (`StintTracker.ValidLaps`), senão a do stint anterior → o piloto andou a prova inteira abaixo do "mínimo possível" do treino (2.73) e a P2 marcou `−1 PARADA ✗`. Só afrouxa: um stint mais pesado (tráfego) não aperta o limite (decisão do Claude).
- **Box refeito em toda passagem pela linha** (D2, Allan) → com `X` automático, fora do INATIVO; plano novo só se o `X` mudou. Um `X` manual (±1) fica até "auto" ou uma parada com reabastecimento. Uma linha que traz o `X` automático para trás não mostra `BOX ↓` (decisão do Claude: o chip já muda; a pílula fica para a queda do V31-7 e da meta). Com isso, no teste da prova longa a 2,75 L/v as passagens pela linha adiantam o box antes de o painel ficar PIT, e a queda do V31-7 só aparece no meio da volta.
- **Meta de uma parada a menos** (D3, Allan: "pode escolher sozinho") → `StopsState.GoalStops` (P ou P − 1) e `PlanFuelL` (`c`); `StintPlanner.StopsFor` é o `P` do `RaceOutlook`. Escolhas do Claude:
  - durante a volta de histerese antes da queda, `c = max(ALVO_{P−1}, limite)`: um `X` com `c` abaixo do limite faria o V31-7 derrubar o box no meio da volta;
  - `BOX ↓` na queda da meta só com `X` automático;
  - a meta é decidida só nos pontos onde um `X` automático pode ser escolhido (entrada no modo, passagens pela linha, volta de saída com reabastecimento, largada, "auto", `X` que passou);
  - **pelo replay de Daytona:** com a meta, o `X` vai para a abertura da janela de `P − 1` paradas (a volta depois da última que `c` cobre) quando ela é factível. O `floor` parava 0,002 volta cedo e a meta se perdia em silêncio, com `OK` na P1. E a meta só vale se uma volta inteira de box mantém os dois lados no limite: só com `ALVO_{P−1}` ela ficava de pé com o box na 16, que deixava 19 voltas para 45,5 L (2,39 < 2,47), e a P1 dizia `NO BOX: CHEIO · ÚLTIMA PARADA` antes de mais uma parada;
  - a queda da meta tolera 0,1 volta de diferença onde a linha é amostrada (13,02 → 14,01): sem isso, "uma volta" levava duas.
- **`PRÓX` e P2 seguem a meta** (D5) → `OutlookInput.GoalStops` (abaixo de 1 segue o `P`; acima do `P` é limitado ao `P`); um splash que não cabe no espaço livre vira `CHEIO` (antes: os litros do espaço livre); L2 com `META −1 PARADA` quando a meta é `P − 1`; o espaço livre no box usa `c`.
- **P1** (D4, Allan) → o AZUL do modo com paradas diz `BOX EM {N.N} v` (`GlanceView.DecisionIsBoxLaps`), mesmo sem referência de L/v (só depende do `Lr_stint`); a linha `FIM: FALTAM` vira `NO BOX: PÔR {N} L · ÚLTIMA PARADA` / `NO BOX: CHEIO · MAIS {k}` / `NO BOX: CHEIO · ÚLTIMA PARADA` (`NoBox`, `NoBoxLiters`, `NoBoxMore`, `NoBoxIsEstimate`), com o número do `PRÓX`. `NoBoxLiters` é 0 sem a linha (não NaN), para as views de prévia da v3 continuarem iguais às do builder. O texto encurta para `· ÚLTIMA` só quando não cabe (os litros mais largos, `~999 L`, a 1x). Prévia nova `p1-stint-meta.svg`; `p1-stint-ultima-parada.svg` com `NO BOX: PÔR 9 L`.
- **Diagnóstico** (D6) → evento novo `LapGoal` (`lap`, `goalStops`, `planFuelL`, `nextL`; −1 = `CHEIO`, NaN = sem linha) junto com cada `LapPlan`, porque o `LapPlan` já usa os seis campos do registro. O replay imprime `meta {P} c {c} NO BOX {PÔR N L|CHEIO}` e `OK BOX EM {N.N} v`.
- **Regressão** → `DaytonaRegressionTests` roda a `.ibt` da corrida (265 MB, fora do git) com os perfis do pacote; pulado sem o arquivo (CI) ou sem `feedback/2026-12-22/x/profiles`; `FUELPACE_DAYTONA_IBT` aponta outro caminho.

### Revisão final (2026-12-22)

- A meta vai para a página 2 e para a linha `NO BOX` como "uma a menos" (`StopsState.GoalIsMinusOne` → `OutlookInput.GoalIsMinusOne`), e o `RaceOutlook` a conta para o `P` do momento (`RaceOutlook.GoalStops` = `P`, ou `max(meta da linha, P − 1)` com a meta, até `P`) → decidida só na linha, a meta em número absoluto ficava velha quando o `P` subia no meio da volta (uma volta pesada, uma volta a mais na estimativa da prova por tempo): a P2 marcava `META −1 PARADA` e a P1 `CHEIO · ÚLTIMA PARADA` com duas paradas pela frente. Quando o `P` cai até a meta, ela fica `P`, sem `META`.
- `NO BOX: CHEIO` conta uma parada a mais com a pílula `+1 PARADA` (o box antes da janela abrir) → sem isso a P1 dizia `ÚLTIMA PARADA` ao lado da pílula.
- Com a meta, a volta da abertura da janela só substitui a última que `c` cobre quando pede menos do stint mais apertado (`WorseStint`) → sempre que era factível ela pedia toda a economia neste stint (Daytona com limite 2,30: 2,37 L/v até o box e 2,68 depois, em vez de 2,54 e 2,53). Empate fica com a volta de baixo.
