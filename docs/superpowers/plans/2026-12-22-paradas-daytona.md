# Paradas: correções de Daytona, plano de execução

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** no modo com paradas, o box vai para a última volta possível a cada volta, o overlay planeja sozinho uma parada a menos quando a economia está dentro do limite (que passa a seguir a corrida) e a página 1 mostra um número só de "quanto pôr".

**Architecture:** o limite factível do `FuelStrategyEngine` ganha um termo pela média da corrida. O `StintPlanner` passa a refazer o `X` em toda passagem pela linha (quando ele não é manual) e escolhe a meta de paradas (P ou P − 1), com o consumo do plano `c`. O `RaceOutlook` usa essa meta no `PRÓX`. O `GlanceViewBuilder` / `GlanceLayout` trocam o `FOLGA ATÉ O BOX` por `BOX EM N.N v` e o `FIM: FALTAM` pela linha `NO BOX`.

**Tech Stack:** .NET 10, C#, xUnit v3, Direct2D (só no layout, compila no Linux).

**Spec:** `docs/superpowers/specs/2026-12-22-paradas-daytona-design.md` (D1–D6), sobre `docs/PRD-v3.1-paradas.md`.

## Global Constraints

- Ambiente: Linux, `export PATH=$HOME/.dotnet:$PATH`. Antes de cada commit: `dotnet build FuelPace.sln` com 0 avisos e `dotnet test FuelPace.Linux.slnf` verde. O CI roda em windows-latest: nada que dependa do Linux.
- TDD: o teste primeiro, vendo falhar pelo motivo certo.
- Zero alocação depois do aquecimento no `StintPlanner`, `RaceOutlookCalculator`, builders e layouts (o `HotPathAllocationTests` tem que continuar verde).
- Arredondamento na fronteira com `StopsMath.Round2` / `Ceil` / `Floor` (nunca direto no `double`).
- Textos da UI em pt-BR, exatos: `BOX EM`, `v`, `NO BOX: PÔR {N} L · ÚLTIMA PARADA`, `NO BOX: CHEIO · MAIS {k}`, `NO BOX: CHEIO · ÚLTIMA PARADA`, `META`. Código e comentários em inglês, no estilo do repositório.
- O limite novo só afrouxa: `feasible = min(baseline.Mean × (1 − s), baseline.Min, raceMean × (1 − s))`.
- Meta P − 1 só com `P ≥ 2`, `LapsToFlag > 0` e `Round2(c₋₁) ≥ Round2(limite)`.
- Commits pequenos (Conventional Commits) terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Nunca `git add .claude/`. Sem push.

## Review Focus

1. **Troca de piloto ou volta à garagem no meio do stint:** com o `X` refeito a cada volta, um `X` manual não pode sobreviver a uma parada com reabastecimento (regra atual: a volta de saída dá o automático). Teste na Task 2 (`A_manual_box_lap_ends_with_a_refuelled_stop`).
2. **Bandeira amarela longa** (`Lr` estimado, consumo baixo): a meta P − 1 pode entrar só por causa das voltas lentas. Ela segue a mesma regra, mas a linha `NO BOX` mostra `~`. Teste na Task 5 (`No_box_line_is_an_estimate_under_caution`).
3. **Stint novo sem 3 voltas válidas:** o limite usa a média do stint anterior e não volta para o do treino. Teste na Task 1 (`Feasible_limit_uses_the_previous_stint_until_three_valid_laps`).
4. **Voltas inválidas no stint** (incidente, pit): não contam para as 3 voltas válidas. Teste na Task 1 (`Valid_laps_skip_laps_with_reasons`).
5. **A meta cai e o box recua no meio de um stint:** o `X` não pode ficar atrás do carro e o `BOX ↓` aparece. Teste na Task 3 (`Dropping_the_goal_moves_the_box_back_with_box_down`).

---

### Task 1: limite factível pela corrida (D1)

**Files:**
- Modify: `src/FuelPace.Core/Pipeline/StintTracker.cs` (expor `ValidLaps`), `src/FuelPace.Core/Strategy/StrategyInput.cs`, `src/FuelPace.Core/Strategy/FuelStrategyEngine.cs`, `src/FuelPace.Core/Pipeline/TelemetryPipeline.cs` (preencher os campos novos)
- Test: `tests/FuelPace.Tests/Pipeline/StintTrackerTests.cs`, `tests/FuelPace.Tests/Strategy/FuelStrategyEngineTests.cs`

**Interfaces:**
- Produces: `StintTracker.ValidLaps` (int, voltas sem motivo no stint, zera no `StartStint`/`Reset`); `StrategyInput.StintValidLaps` (int) e `StrategyInput.PreviousStintMeanL` (double, NaN = nenhum, default NaN); `FuelStrategyEngine.RaceMeanMinLaps = 3` (const).

- [ ] **Step 1: testes que falham**
  - `Valid_laps_skip_laps_with_reasons` (StintTracker): 3 voltas válidas + 1 com `incident` → `ValidLaps == 3`, `LapsDone == 4`; um stint novo zera.
  - `Feasible_limit_follows_the_race_after_three_valid_laps` (engine): baseline mean 2.90, min 2.86, s 0.06; `StintMeanL = 2.63`, `StintValidLaps = 3` → `FeasibleMinL == 2.63 × 0.94` (2.4722); com `StintValidLaps = 2` e `PreviousStintMeanL = NaN` → `2.90 × 0.94` (2.726).
  - `Feasible_limit_uses_the_previous_stint_until_three_valid_laps`: `StintValidLaps = 1`, `PreviousStintMeanL = 2.55` → `2.55 × 0.94`.
  - `Feasible_limit_never_rises_with_a_heavier_race`: `StintMeanL = 3.20`, 5 válidas → continua `2.726`.
  - Daytona em números: com o limite 2.4722 e um alvo de 2.57, o estado é AZUL ou VERMELHO, nunca NÃO FACTÍVEL.
- [ ] **Step 2:** `dotnet test FuelPace.Linux.slnf --filter "FullyQualifiedName~StintTracker|FullyQualifiedName~FuelStrategyEngine"` → os novos FALHAM (campos inexistentes / limite 2.726).
- [ ] **Step 3: implementar.** No engine: `raceMean = StintValidLaps >= RaceMeanMinLaps ? StintMeanL : PreviousStintMeanL`; com `raceMean > 0`, `feasible = Math.Min(feasible, raceMean × (1 − cfg.MaxSavingFraction))`. No pipeline: `StintValidLaps = _stint.ValidLaps`, `PreviousStintMeanL = _stint.PreviousStintMeanL`.
- [ ] **Step 4:** build com 0 avisos e `dotnet test FuelPace.Linux.slnf` verdes. Se algum teste antigo do engine usava a média do stint abaixo do baseline e esperava NÃO FACTÍVEL, conferir se ele contradiz D1. Se contradiz, ajustar o valor esperado e citar D1 no comentário do teste.
- [ ] **Step 5: commit** `fix(strategy): the feasible limit follows the race's own laps when they burn less than practice`.

### Task 2: box refeito a cada volta (D2)

**Files:**
- Modify: `src/FuelPace.Core/Strategy/StintPlanner.cs`
- Test: `tests/FuelPace.Tests/Strategy/StintPlannerTests.cs`, `tests/FuelPace.Tests/Pipeline/StopsPipelineTests.cs` (só ajustar o que esperava o `X` fixo)

**Interfaces:**
- Consumes: `PlannerInput.CrossedLine`, `_manual`.
- Produces: comportamento novo. Em `Update`, fora do INATIVO, com `CrossedLine && !_manual`, chama `SetAuto` e marca `NewPlan` só se o `X` mudou.

- [ ] **Step 1: testes que falham** (fixture `At`, MÉD 2.37):
  - `The_line_moves_an_automatic_box_lap_to_the_latest_lap`: a partir do `AfterRefuelAtLap100` (X 140), passagem pela linha na volta 101 com 97 L → `X == 101 + floor(96.5 / 2.37 − 1)` = 140; com 99 L (gastou menos, impossível mas serve de teste) → 141, e `NewPlan == true`; outra passagem que dá o mesmo X → `NewPlan == false`.
  - `Mid_lap_never_moves_the_box_lap`: na volta 101 com pct 0.5, sem `CrossedLine` e mais combustível → o X não muda.
  - `A_manual_box_lap_stays_at_the_line`: depois de `Adjust(+1)` (X 141 manual), a passagem pela linha com o automático em 139 → continua 141; `BackToAuto` → 139.
  - `A_manual_box_lap_ends_with_a_refuelled_stop`: X manual, parada com reabastecimento, primeira linha depois → o automático.
- [ ] **Step 2:** rodar `--filter FullyQualifiedName~StintPlanner` → os novos FALHAM.
- [ ] **Step 3: implementar** no bloco `if (!p.Inactive)`, depois dos casos de reabastecimento / X que passou e antes dos comandos.
- [ ] **Step 4:** a asserção `// fixed from the crossing on` (StintPlannerTests ~linha 385) só olha o meio da volta, por isso continua valendo. Atualizar o comentário. Rodar o `dotnet test FuelPace.Linux.slnf` todo. Testes do `StopsPipelineTests` que esperavam o X fixo numa linha: trocar o valor pelo automático e citar D2 no comentário.
- [ ] **Step 5: commit** `feat(planner): an automatic box lap moves to the latest lap at every line crossing`.

### Task 3: meta de uma parada a menos (D3)

**Files:**
- Modify: `src/FuelPace.Core/Strategy/StintPlanner.cs`, `src/FuelPace.Core/Strategy/StopsState.cs`
- Test: `tests/FuelPace.Tests/Strategy/StintPlannerTests.cs`

**Interfaces:**
- Consumes: `PlannerInput.LapsToFlag`, `UsableTankL`, `FeasibleMinL`, `PlanMeanL`, `FuelL`, `ReserveL`.
- Produces: `StopsState.GoalStops` (int, −1 = desconhecido; P ou P − 1 no modo com paradas) e `StopsState.PlanFuelL` (double, `c`; NaN fora do modo com paradas), os dois em `StopsState.None`; `public static int StintPlanner.StopsFor(double usable, double lapsToFlag, double meanL, double usableTank)` = `StopsMath.Ceil(max(0, Lr × MÉD − usable) / U)`. O `RaceOutlookCalculator` passa a chamá-la (DRY).

- [ ] **Step 1: testes que falham** (números de Daytona: `res 0.5`, `U 45.5`, MÉD 2.63, limite 2.4722, pit entry na linha):
  - `One_stop_less_when_its_burn_is_feasible`: volta 4, pct 0, C 36.04, `LapsToFlag 32` → usable 35.54; P = ceil((84.16 − 35.54) / 45.5) = 2; c₋₁ = (35.54 + 45.5) / 32 = 2.5325 ≥ 2.47 → `GoalStops == 1`, `PlanFuelL == 2.5325`, `X == 4 + floor(35.54 / 2.5325 − 1)` = 17.
  - `Full_stops_when_one_less_is_not_feasible`: o mesmo com o limite 2.73 → `GoalStops == 2`, `PlanFuelL == 2.63`, X = 4 + floor(35.54 / 2.63 − 1) = 16.
  - `No_goal_without_laps_to_the_flag`: `LapsToFlag = NaN` → `GoalStops == -1`, `c = MÉD`. Os testes antigos continuam iguais.
  - `Dropping_the_goal_moves_the_box_back_with_box_down`: meta 1 ativa; a passagem seguinte com c₋₁ abaixo do limite ainda mantém a meta (histerese). Uma volta inteira depois ela cai: `GoalStops == 2`, X recua para o valor com MÉD (nunca atrás do carro) e `Pills` tem `BoxDown`.
  - `A_manual_box_lap_ignores_the_goal`: com o X manual, a meta muda e o X não.
- [ ] **Step 2:** rodar o filtro → os novos FALHAM.
- [ ] **Step 3: implementar.** A meta é decidida nas passagens pela linha, ao entrar no modo com paradas e nos pontos onde o `SetAuto` já roda. A queda segue a regra de posição (`Lap + LapDistPct`, 1 volta inteira) de `UpdateMode`, com campos próprios (`_goalPending`, `_goalPendingSince`). O `SetAuto` usa `c`: `X = max(MinBoxLap, Lap + Floor(usable / c − (PitEntry − LapDistPct)))`. O `Drop` (V31-7) não muda.
- [ ] **Step 4:** testes todos verdes, e o `HotPathAllocationTests` também.
- [ ] **Step 5: commit** `feat(planner): plan one stop less when its burn is within the feasible limit`.

### Task 4: `PRÓX`, página 2 e pipeline seguem a meta (D5)

**Files:**
- Modify: `src/FuelPace.Core/Strategy/RaceOutlook.cs`, `src/FuelPace.Core/Strategy/StopsState.cs` (`RaceOutlook.MinusOneIsGoal`), `src/FuelPace.Core/Pipeline/TelemetryPipeline.cs`, `src/FuelPace.Core/Display/RaceView.cs`, `RaceViewBuilder.cs`, `src/FuelPace.App/Overlay/RaceLayout.cs`
- Test: `tests/FuelPace.Tests/Strategy/RaceOutlookTests.cs`, `tests/FuelPace.Tests/Display/RaceViewBuilderTests.cs`, `tests/FuelPace.App.Tests/Overlay/RaceLayoutTests.cs`

**Interfaces:**
- Consumes: `StopsState.GoalStops`, `PlanFuelL` (Task 3), `StintPlanner.StopsFor`.
- Produces: `OutlookInput.GoalStops` (int, −1 = segue o P); `RaceOutlook.MinusOneIsGoal` (bool); `RaceOutlook.NextLiters` = o único número de "quanto pôr" (`Next == Liters`), ou `Next == Full`; `RaceView.MinusOneIsGoal` (bool).

- [ ] **Step 1: testes que falham:**
  - `Next_fill_follows_the_goal`: P 2, `GoalStops 1`, Need 48.6, U 45.5, livre no box 43 → `Next == Full` (o splash limitado ao tanque é cheio), `MinusOneIsGoal == true`.
  - `Daytona_last_splash_is_six_liters` (a parada da volta 33): C 2.53, res 0.5, Lr 2.04, MÉD 2.56, margem 1, `GoalStops 1`, livre 43 → `NextLiters` ≈ 5.74 e o `RaceViewBuilder` mostra 6.
  - `Splash_capped_by_the_tank_is_full`: Need + margem > livre → `Next == Full` (antes: `Liters` com o espaço livre).
  - RaceViewBuilder / RaceLayout: com `MinusOneIsGoal`, L2 começa com `META ` e o resto do texto não muda; sem a meta, igual a hoje.
- [ ] **Step 2:** rodar → FALHAM.
- [ ] **Step 3: implementar.** `P` sai de `StopsFor`; `GoalStops ≥ 2 → Full`; `== 1 → Need + margem × MÉD`, e acima do espaço livre vira `Full`; `GoalStops = −1` segue o P (o comportamento de antes). No pipeline: `OutlookInput.GoalStops = stops.GoalStops`, e `FreeTankAtBoxL = cap − max(0, C − Lr_stint × c)`, com `c = stops.PlanFuelL` (fallback `planMean`).
- [ ] **Step 4:** tudo verde. Os testes antigos do `RaceOutlook` que esperavam `Liters` limitado ao espaço livre passam a esperar `Full` (decisão D5, citar no comentário).
- [ ] **Step 5: commit** `feat(race-page): next fill and the minus-one line follow the planner's goal`.

### Task 5: página 1, `BOX EM` e linha `NO BOX` no view (D4, Core)

**Files:**
- Modify: `src/FuelPace.Core/Display/GlanceView.cs`, `GlanceViewBuilder.cs`
- Test: `tests/FuelPace.Tests/Display/GlanceViewBuilderTests.cs`

**Interfaces:**
- Consumes: `RaceOutlook.Next`, `NextLiters`, `IsEstimate`, `StopsState.GoalStops`, `BoxLapsRemaining`.
- Produces: no `GlanceView`, sai `EndShortL` / `EndShortIsEstimate` e entram `NoBox` (`enum NoBoxKind : byte { None, Liters, Full }`), `NoBoxLiters` (float, inteiro para cima), `NoBoxMore` (sbyte, paradas da meta depois desta; 0 = última) e `NoBoxIsEstimate` (bool). No AZUL do modo com paradas, `DecisionValue = BoxIn` (voltas até o box, 0,1 para cima) e um flag novo `DecisionIsBoxLaps = true`.

- [ ] **Step 1: testes que falham** (trocar os de `EndShortL`, ~linhas 520–546):
  - `Blue_in_stops_mode_says_laps_to_the_box`: AZUL, `BoxLapsRemaining 3.37` → `DecisionValue == 3.4f`, `DecisionIsBoxLaps`. No modo corrida, `DecisionIsBoxLaps == false` e a folga em L como hoje.
  - `No_box_line_with_the_last_splash`: `GoalStops 1`, `Next Liters 5.74` → `NoBox == Liters`, `NoBoxLiters == 6f`, `NoBoxMore == 0`.
  - `No_box_line_full_with_more_stops`: `GoalStops 3`, `Next Full` → `NoBox == Full`, `NoBoxMore == 2`.
  - `No_box_line_is_an_estimate_under_caution`: `Outlook.IsEstimate` → `NoBoxIsEstimate`.
  - `No_line_out_of_stops_mode_or_not_feasible_or_inactive`: `NoBox == None` nos três casos.
- [ ] **Step 2:** rodar → FALHAM (campos inexistentes).
- [ ] **Step 3: implementar** no lugar do bloco `Feedback 2026-12-19` do builder. `NoBoxMore = GoalStops − 1` com a meta conhecida, senão `Outlook.Stops − 1`.
- [ ] **Step 4:** Core verde (o App vai quebrar no `EndShortL`: corrigir na Task 6, no mesmo commit se precisar compilar a solução; senão Tasks 5 e 6 viram um commit só).
- [ ] **Step 5: commit** (junto com a Task 6 se o build da solução exigir) `feat(stint-page): blue counts laps to the box and the NO BOX line replaces FIM`.

### Task 6: página 1 no overlay e previews (D4, App)

**Files:**
- Modify: `src/FuelPace.App/Overlay/GlanceLayout.cs`, `src/FuelPace.App/Overlay/GlancePreviews.cs`, `tools/FuelPace.Preview/Program.cs` (se listar nomes)
- Test: `tests/FuelPace.App.Tests/Overlay/StopsGlanceLayoutTests.cs`

**Interfaces:**
- Consumes: os campos da Task 5.

- [ ] **Step 1: testes que falham** (trocar os de `FIM: FALTAM` e `ATÉ O BOX`):
  - `Blue_stops_block_reads_box_em_laps`: o F1 desenha `BOX EM` (rótulo de uma linha), `3.4` e `v`, sem `FOLGA` nem `ATÉ O BOX`, e mantém o `+1 v −0.05` à direita.
  - `No_box_line_texts`: `NO BOX: PÔR 6 L · ÚLTIMA PARADA`, `NO BOX: CHEIO · MAIS 2`, `NO BOX: CHEIO · ÚLTIMA PARADA`, com `~` antes do número sob amarela; cor âmbar (`GlanceTheme.BoxAmberBg`); a altura igual à da antiga linha `FIM` (`Gap + EndFont`).
  - O pior caso de largura (`NO BOX: PÔR ~999 L · ÚLTIMA PARADA` a 1x) cabe no painel. Se não couber, encurtar para `· ÚLTIMA` e registrar no PRD.
- [ ] **Step 2:** rodar `dotnet test tests/FuelPace.App.Tests --filter FullyQualifiedName~StopsGlanceLayout` → FALHAM.
- [ ] **Step 3: implementar.** `DecisionBlock`: com `v.DecisionIsBoxLaps`, rótulo `BOX EM` (fonte `DecisionLabelFont`), número com 1 casa e unidade `v`. `EndShort` vira `NoBoxLine`. Apagar `ToBoxFont` / `ToBoxLineGap` se não forem mais usados. Previews: `p1-stint-ultima-parada` passa a mostrar a linha `NO BOX`, e entra um preview `p1-stint-meta` (meta −1, VERMELHO `ECONOMIZE`).
- [ ] **Step 4:** `dotnet build FuelPace.sln` (0 avisos) e `dotnet test FuelPace.Linux.slnf` verdes. Gerar os PNGs dos previews com `dotnet run --project tools/FuelPace.Preview` só se ele rodar no Linux; senão registrar que o CI do Windows gera.
- [ ] **Step 5: commit** `feat(overlay): BOX EM on the blue block and the NO BOX line`.

### Task 7: diagnóstico, regressão de Daytona e documentos (D6)

**Files:**
- Modify: `src/FuelPace.Core/Diagnostics/DiagEvent.cs`, `DiagEventCatalog.cs`, `src/FuelPace.Core/Pipeline/TelemetryPipeline.cs` (`EmitLapPlan`), `tools/FuelPace.Replay/ReplayCli.cs`, `docs/PRD-v3.1-paradas.md` (§4.3, §5, §6.1–6.3), `docs/v3.1/decisoes.md`, `CHANGELOG.md`
- Create: `tests/FuelPace.Tests/Race/DaytonaRegressionTests.cs`, `docs/feedback/2026-12-22.md`
- Test: `tests/FuelPace.Tests/Pipeline/StopsPipelineTests.cs` (o `LapPlan` ~linha 463), `tests/FuelPace.Tests/Tools/ReplayCliTests.cs`

**Interfaces:**
- Produces: `DiagEvent.LapGoal`, registrado como `("LapGoal", "strategy", "lap", "goalStops", "planFuelL", "nextL")`: `i0` = volta, `i1` = `GoalStops`, `a` = `PlanFuelL`, `b` = `NoBoxLiters` ou −1 para cheio. Emitido junto com o `LapPlan`, nas mesmas condições. A linha do replay ganha `meta {GoalStops}  c {PlanFuelL:F2}  NO BOX {PÔR N L|CHEIO}`.

- [ ] **Step 1: testes que falham:**
  - StopsPipelineTests: cada `LapPlan` tem um `LapGoal` na mesma volta.
  - ReplayCliTests: a linha `PARADAS` traz `meta` e `NO BOX`.
  - `DaytonaRegressionTests.Race_replay_plans_one_stop_and_six_liters_at_the_last_stop`: `Assert.SkipUnless` o arquivo `feedback/2026-12-22/bmwm8gte_daytona 2011 road 2026-12-22 18-12-38.ibt` (variável `FUELPACE_DAYTONA_IBT` como o Zolder). Profiles copiados do bundle (`feedback/2026-12-22/x/profiles`) numa pasta temporária. Usar o `ReplayHarness` / `ReplayCli` como os testes do Zolder. Asserções sobre as views publicadas: na volta 5 do stint 1, `GoalStops == 1` e `BoxLap ≥ 17`; no stint 2, `BoxLap == 33` antes do fim da volta 32; no pit road da volta 33, `NoBox == Liters` e `NoBoxLiters == 6`; nenhuma view com `DecisionIsBoxLaps == false` no AZUL do modo com paradas.
- [ ] **Step 2:** rodar → FALHAM (o de Daytona roda localmente, porque o arquivo existe).
- [ ] **Step 3: implementar** o evento, o replay e os documentos. PRD: §4.3 (X refeito a cada volta, meta P − 1), §5 (F1 `BOX EM`, linha `NO BOX`, sem `FOLGA ATÉ O BOX` / `FIM`), §6.2 (`META`), §6.3 (`PRÓX` pela meta; limitado = `CHEIO`), cada um com *(Allan, 2026-12-22)*. `docs/feedback/2026-12-22.md` no formato do `2026-12-19.md`: a tabela de fatos do spec, as causas, os testes, o build.
- [ ] **Step 4:** `dotnet build FuelPace.sln` (0 avisos), `dotnet test FuelPace.Linux.slnf` verde e o replay de Daytona impresso de novo para conferir à mão (meta, X, NO BOX).
- [ ] **Step 5: commit** `test(race): Daytona replay plans one stop; LapGoal diagnostics and docs`.
