# PRD v3.1: contratos pendentes (Onda 0)

O que a Onda 0 entregou além do texto do brief. Nenhum nome ou tipo do brief mudou; os itens abaixo são acréscimos.

## Necessários para manter o comportamento atual

- `StrategyInput()`: construtor sem parâmetros explícito; `LapsRemainingOverride` nasce `double.NaN` (com `default(StrategyInput)` continua 0: use `new()`).
- `AppSettings.Equals(AppSettings?)` / `GetHashCode()` próprios: comparam `WheelButtons` item a item. Uma propriedade nova do `AppSettings` precisa entrar neles.
- `GlanceView.LapsPossible/LapsRemaining`: NaN = "—" (antes −1); o `GlanceLayout` aceita NaN ou negativo como "—".

## Acréscimos

- `StopsState.None`, `RaceOutlook.None`, `StintHistory.None` (valores "nada": NaN, −1, `Available = false`).
- `PitLearner.Reset()`.
- `GlanceConfig(…, double BoxAmberLaps = 3, double BoxRedLaps = 1)` como parâmetros posicionais opcionais; `GlanceConfig.DefaultBoxAmberLaps/DefaultBoxRedLaps`.
- `OverlayStatePublisher.Publish(in OverlayState, in GlanceView, in RaceView)` e `ReadRaceView()`.
- `TelemetryPipeline.StopsConfig` (leitura), `internal TelemetryPipeline.PendingStintRequests` → `(int Delta, bool Auto)`.
- `HotkeySettings.DefaultTogglePage/DefaultStintPlus/DefaultStintMinus/DefaultStintAuto`.
- `FuelPace.Core.csproj`: `InternalsVisibleTo FuelPace.App.Tests`.
- `RaceView.MinusOnePct` não tem valor "sem dados" no brief: o esqueleto escreve 0 (`ShowMinusOne = false`); a frente B decide.

## Rodada de correção 1 (decisão do controlador)

- `ProfileStore.UpdateLearned(string key, double? pitEntryPct, double? pitLossSec)` passa a devolver `ProfileDocument?` (o documento salvo; null quando nada foi salvo). O esqueleto devolve null; a frente E implementa.
- `TelemetryPipeline.SaveLearned` instala o documento devolvido no contexto da sessão pelo mesmo laço `CompareExchange` do `SaveCapture`, agora extraído para `internal TelemetryPipeline.InstallSavedProfile(string profileKey, ProfileDocument doc)` (só quando a chave do perfil ainda é a mesma). Leitura para testes: `internal TelemetryPipeline.CurrentProfile`.

