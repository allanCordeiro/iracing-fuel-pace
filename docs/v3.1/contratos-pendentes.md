# PRD v3.1: contratos pendentes (resolução da integração)

Na Onda 1 cada frente anotou em `contratos-pendentes-<frente>.md` o que acrescentou aos contratos da Onda 0. A integração
(Onda 2) juntou as notas aqui e resolveu cada uma. **Situação:** todos os itens são acréscimos aditivos (nenhum nome ou
tipo da Onda 0 mudou) e ficam como estão, já no código e cobertos por testes; os itens que pediam ação estão abaixo.

## Itens que pediam ação

| Nota | Resolução |
|---|---|
| Onda 0: atalhos `Ctrl+Shift+Up/Down` só no log até o parser da frente D | Feito: a ponte saiu do `AgentHost`; os quatro atalhos são registrados como os outros (`10861c6`). |
| Onda 0: `RaceView.MinusOnePct` sem valor "sem dados" | A frente B decidiu: guarda o negativo (`−8`); sem dado, `ShowMinusOne = false`. Fica. |
| Onda 0 (correção 1): `UpdateLearned` devolve o documento e o pipeline o instala | Feito pelas frentes 0 e E; teste de ponta a ponta em `PitLearningPipelineTests`. |
| A / C: `StopsState.InCar` declarado pelas duas | Feito: uma declaração e uma atribuição (merge da frente C). |
| C: `AgentHost.RegisterV31` / exceção do texto padrão | Feito: a exceção saiu (`10861c6`). |
| E: closure do `SaveLearned` alocava 72 B antes dos testes de nulo | Feito pela frente A (`4c36271`); `HotPathAllocationTests` verdes com o `PitLearner` real. |
| E (rodada 1): trocar a chamada para `UpdateLearned(SessionInfo, …)` | Feito (`7232a15`): a primeira sessão cria o perfil. |
| C: `SetBoundDevices` novo em `IWheelButtons` | Fica: membro da interface da frente C, implementado pelo `WheelButtonReader` e pelo `FakeWheelButtons`. |

## Onda 0

O que a Onda 0 entregou além do texto do brief. Nenhum nome ou tipo do brief mudou; os itens abaixo são acréscimos.

### Necessários para manter o comportamento atual

- `StrategyInput()`: construtor sem parâmetros explícito; `LapsRemainingOverride` nasce `double.NaN` (com `default(StrategyInput)` continua 0: use `new()`).
- `AppSettings.Equals(AppSettings?)` / `GetHashCode()` próprios: comparam `WheelButtons` item a item. Uma propriedade nova do `AppSettings` precisa entrar neles.
- `GlanceView.LapsPossible/LapsRemaining`: NaN = "—" (antes −1); o `GlanceLayout` aceita NaN ou negativo como "—".

### Acréscimos

- `StopsState.None`, `RaceOutlook.None`, `StintHistory.None` (valores "nada": NaN, −1, `Available = false`).
- `PitLearner.Reset()`.
- `GlanceConfig(…, double BoxAmberLaps = 3, double BoxRedLaps = 1)` como parâmetros posicionais opcionais; `GlanceConfig.DefaultBoxAmberLaps/DefaultBoxRedLaps`.
- `OverlayStatePublisher.Publish(in OverlayState, in GlanceView, in RaceView)` e `ReadRaceView()`.
- `TelemetryPipeline.StopsConfig` (leitura), `internal TelemetryPipeline.PendingStintRequests` → `(int Delta, bool Auto)`.
- `HotkeySettings.DefaultTogglePage/DefaultStintPlus/DefaultStintMinus/DefaultStintAuto`.
- `FuelPace.Core.csproj`: `InternalsVisibleTo FuelPace.App.Tests`.
- `RaceView.MinusOnePct` não tem valor "sem dados" no brief: o esqueleto escreve 0 (`ShowMinusOne = false`); a frente B decide.

### Rodada de correção 1 (decisão do controlador)

- `ProfileStore.UpdateLearned(string key, double? pitEntryPct, double? pitLossSec)` passa a devolver `ProfileDocument?` (o documento salvo; null quando nada foi salvo). O esqueleto devolve null; a frente E implementa.
- `TelemetryPipeline.SaveLearned` instala o documento devolvido no contexto da sessão pelo mesmo laço `CompareExchange` do `SaveCapture`, agora extraído para `internal TelemetryPipeline.InstallSavedProfile(string profileKey, ProfileDocument doc)` (só quando a chave do perfil ainda é a mesma). Leitura para testes: `internal TelemetryPipeline.CurrentProfile`.

## Frente A

Nenhum nome ou tipo da Onda 0 mudou. Acréscimos:

- `public static StopsPills StintPlanner.OutlookPills(in StopsState s, bool caution)`: as pílulas que dependem do `RaceOutlook` (`Window`, `PitCaution`, `ExtraStop`); o pipeline as soma às de `Update` (`Max`, `BoxDown`).
- `public static double StintPlanner.LapsToBox(int boxLap, int lap, double lapDistPct, double pitEntryPct)`: o `Lr_stint` do §4.3, usado pelo pipeline na chamada 2 de prova (com o X da execução anterior).
- `public const double StintPlanner.MaxPillS = 2` (DP7).
- `StintTracker.PreviousStintMeanL` (double, NaN = nenhum), `StintTracker.History` (`StintHistory`) e `StintTracker.HistoryStints = 4`.
- `internal static class StopsMath` (Core): `Round2` em `decimal`, `Ceil`/`Floor` com tolerância de 1e-9 (V31-R3).
- Engine: `TargetIsEstimate` ganhou `&& double.IsNaN(input.LapsRemainingOverride)` (flag de exibição; autorizado nas notas da frente A).
- Semântica de `PlannerInput.RefuelledThisStop` (documentada no campo): fica ligado do reabastecimento (ou da volta ao carro) até o primeiro cruzamento fora do INATIVO; nesse intervalo, fora do INATIVO, o X segue o automático.
- Semântica de `PlannerInput.ShownState`: o estado exibido da chamada 2 com o X da execução anterior (o pipeline faz essa chamada antes do planejador).

### Rodada de correção 1

- `PlannerInput.LapsToFlag` (double; NaN ou ≤ 0 = sem teto): o `Lr` até a bandeirada; o planejador limita `Lr_stint` a ele (decisão do Allan, último stint).
- `public bool StintPlanner.NewPlan { get; }`: a última `Update` mudou o plano por um motivo que o piloto deve ver na hora; o pipeline só zera a histerese exibida nesse caso.
- `StopsState.InCar` (bool): o piloto está no carro. A frente C acrescenta o mesmo campo; a integração resolve a sobreposição (mesmo nome, tipo e expressão).

## Frente C

Nenhum tipo ou assinatura da Onda 0 mudou. `CommandRouter`, `PageController` e `IWheelButtons` ficaram com as assinaturas da Onda 0. O que vem abaixo é acréscimo.

### Acréscimos

- `AgentHost(…, TimeProvider clock, IWheelButtons? wheel = null)`: parâmetro opcional no fim do construtor; null significa sem volante.
- `internal OverlayPage AgentHost.LastRenderedPage` e `internal OverlayViewOptions? AgentHost.ViewOptionsInUse`, ambos para testes e lidos no thread de UI.
- `internal static TimeSpan AgentHost.LearnTimeout` (10 s).
- `FuelPace.Agent.Input.WheelButtonReader` (público, `IWheelButtons` e `IDisposable`):
  - construtor `(nint hwnd, Func<DiagLog>? log = null)`;
  - constantes `MaxDevices = 16`, `MaxButtons = 128` e `RescanSteps = 300`;
  - o seam interno: `IWheelBackend`, `IWheelDevice`, o construtor `(Func<IWheelBackend>, …)`, `Attach()` e `Step()`.
- `FuelPace.Agent.csproj`:
  - `Vortice.DirectInput` 3.8.3;
  - `<InternalsVisibleTo Include="FuelPace.Windows.Tests" />`, para o seam do leitor.
- Fakes de teste:
  - `FakeWheelButtons`;
  - `HostRig.Wheel`, passado ao host;
  - `FakeSurface.LastHash`, o `ContentHash` da última lista desenhada.

### Rodada de correção 1

- `StopsState.InCar` (bool, novo campo de contrato, aditivo): o piloto está no carro (`IsOnTrack && !IsReplayPlaying`). Preenchido no `TelemetryPipeline.RunStrategy`, junto de `OnPitRoad`/`Caution` (uma linha, marcada "front C"). A frente A foi avisada para preencher o mesmo campo; a integração resolve a sobreposição.
- `IpcServerContext.Disconnected` (`CancellationToken`, aditivo, em `Ipc/IpcServer.cs`): cancelado quando o cliente desconecta ou o servidor para. Ao lado dele, `IpcServer.Client.Closed`.
- `IWheelButtons.SetBoundDevices(IReadOnlyCollection<Guid>)` (membro novo da interface da frente C): o host informa os dispositivos ligados, no início e quando `WheelButtons` muda.
- `WheelButtonReader.DevicesChanged()` (público, qualquer thread) e `FallbackSteps = 600`. O `RescanSteps` foi removido. O `Program.cs` liga `WM_DEVICECHANGE`/`DBT_DEVNODES_CHANGED` a `DevicesChanged()`.
- `internal bool AgentHost.LearnPending` (testes).

### Removido

- `AgentHost.RegisterV31`. Os quatro atalhos novos passam pelo mesmo registro dos outros. A única exceção é um texto padrão que o parser deste build não lê: ele só vai para o log. Depois do merge da frente D (setas no `Hotkey.TryParse`), esse caminho nunca é tomado e pode sair.

## Frente E

### `TelemetryPipeline.SaveLearned` aloca 72 B no primeiro stop com `store == null`

`SaveLearned(ctx, pitEntryPct, pitLossSec)` captura os parâmetros no lambda. O compilador cria o objeto de closure na
**entrada do método**, antes do `return` de `ctx is null || _store is null || _io is null`. Com o `PitLearner` real, o
`SyntheticRace` (parada na volta 5, dentro da janela medida) dispara `TryTake` e os dois testes
`HotPathAllocationTests.Pipeline_allocates_zero_bytes_per_tick_synthetic` e `Zero_bytes_with_debug_logging_and_frame_tap`
passam a falhar com `allocated 72 bytes` (confirmado: com `TryTake` forçado a false, os 5 testes passam).

Correção mínima (arquivo da frente A; a frente E não o altera): mover a closure para um método próprio, chamado só depois
dos checks:

```csharp
if (ctx is null || _store is not { } store || _io is not { } io) return;
EnqueueLearned(store, io, ctx.ProfileKey, pitEntryPct, pitLossSec);
...
private void EnqueueLearned(ProfileStore store, BackgroundWorkQueue io, string key, double? pitEntryPct, double? pitLossSec)
{
    if (!io.Enqueue(() => { if (store.UpdateLearned(key, pitEntryPct, pitLossSec) is { } doc) InstallSavedProfile(key, doc); }))
        _log.Text(DiagLevel.Error, "storage", "learned pit values not saved: I/O queue disposed");
}
```

### Rodada 1: `ProfileStore.UpdateLearned(SessionInfo info, ...)`

Nova sobrecarga (a de chave continua, contrato da Onda 0): cria o perfil a partir de `info` quando o arquivo não existe,
senão se comporta como a de chave. A integração troca a chamada em `TelemetryPipeline.EnqueueLearned` para
`store.UpdateLearned(ctx.Info, pitEntryPct, pitLossSec)` (e `InstallSavedProfile(ctx.ProfileKey, doc)` continua igual).
