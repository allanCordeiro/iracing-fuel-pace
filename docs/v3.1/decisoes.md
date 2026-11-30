# PRD v3.1: decisões (contexto → escolha → motivo)

Na Onda 1 cada frente registra as suas em `docs/v3.1/decisoes-<frente>.md` (A, B, C, D, E) para não haver conflito de
merge; a integração (Onda 2) junta tudo aqui.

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
- `PitLearner` → `Update` a cada quadro com o tempo médio de volta do stint (senão o da baseline); `TryTake` verdadeiro enfileira `ProfileStore.UpdateLearned(key, …)` no I/O (closure só nesse caso, raro), e o documento que ele devolve entra no contexto da sessão como o de uma captura salva (`InstallSavedProfile`), para o planejador ver os valores sem recarregar; ganha `Reset()` chamado com o histórico (sessão nova). `PlannerInput.PitEntryPct` e `OutlookInput.PitLossS` já leem o perfil.
- Atalhos novos com texto que o `Hotkey.TryParse` ainda não entende (`Ctrl+Shift+Up/Down`) → só uma linha de log (`input`, info); não entram em `HotkeyFailures` nem no aviso da bandeja → até a frente D estender o parser, o piloto não vê "atalho em uso" por um atalho que nunca foi tentado.
- `AppSettings` com `List<WheelBindingSettings>` → a igualdade de record compararia a lista por referência (o host compara configurações; os testes comparam loads) → `Equals`/`GetHashCode` próprios comparam as ligações item a item.
- `OverlayCommand` → `CamelCaseEnumConverter` no próprio enum → `"stintPlus"` no `settings.json` e no IPC.
- `ProfileDocument.PitEntryPct/PitLossSec` → `JsonIgnore(WhenWritingNull)` → um perfil sem valor aprendido continua sem esses campos no arquivo.
- `CurrentSchemaVersion = 3` → o load atual já "migra" um arquivo v2 (normaliza, grava 3); a migração própria v2 → v3 é da frente D.
