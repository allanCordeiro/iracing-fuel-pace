# PRD v3.1: contratos pendentes (frente C)

Nenhum tipo ou assinatura da Onda 0 mudou. `CommandRouter`, `PageController` e `IWheelButtons` ficaram com as assinaturas da Onda 0. O que vem abaixo é acréscimo.

## Acréscimos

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

## Removido

- `AgentHost.RegisterV31`. Os quatro atalhos novos passam pelo mesmo registro dos outros. A única exceção é um texto padrão que o parser deste build não lê: ele só vai para o log. Depois do merge da frente D (setas no `Hotkey.TryParse`), esse caminho nunca é tomado e pode sair.
