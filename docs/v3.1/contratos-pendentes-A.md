# Contratos pendentes · Frente A

Nenhum nome ou tipo da Onda 0 mudou. Acréscimos:

- `public static StopsPills StintPlanner.OutlookPills(in StopsState s, bool caution)`: as pílulas que dependem do `RaceOutlook` (`Window`, `PitCaution`, `ExtraStop`); o pipeline as soma às de `Update` (`Max`, `BoxDown`).
- `public static double StintPlanner.LapsToBox(int boxLap, int lap, double lapDistPct, double pitEntryPct)`: o `Lr_stint` do §4.3, usado pelo pipeline na chamada 2 de prova (com o X da execução anterior).
- `public const double StintPlanner.MaxPillS = 2` (DP7).
- `StintTracker.PreviousStintMeanL` (double, NaN = nenhum), `StintTracker.History` (`StintHistory`) e `StintTracker.HistoryStints = 4`.
- `internal static class StopsMath` (Core): `Round2` em `decimal`, `Ceil`/`Floor` com tolerância de 1e-9 (V31-R3).
- Engine: `TargetIsEstimate` ganhou `&& double.IsNaN(input.LapsRemainingOverride)` (flag de exibição; autorizado nas notas da frente A).
- Semântica de `PlannerInput.RefuelledThisStop` (documentada no campo): fica ligado do reabastecimento (ou da volta ao carro) até o primeiro cruzamento fora do INATIVO; nesse intervalo, fora do INATIVO, o X segue o automático.
- Semântica de `PlannerInput.ShownState`: o estado exibido da chamada 2 com o X da execução anterior (o pipeline faz essa chamada antes do planejador).

## Rodada de correção 1

- `PlannerInput.LapsToFlag` (double; NaN ou ≤ 0 = sem teto): o `Lr` até a bandeirada; o planejador limita `Lr_stint` a ele (decisão do Allan, último stint).
- `public bool StintPlanner.NewPlan { get; }`: a última `Update` mudou o plano por um motivo que o piloto deve ver na hora; o pipeline só zera a histerese exibida nesse caso.
- `StopsState.InCar` (bool): o piloto está no carro. A frente C acrescenta o mesmo campo; a integração resolve a sobreposição (mesmo nome, tipo e expressão).
