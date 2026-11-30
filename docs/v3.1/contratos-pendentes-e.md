# Contratos pendentes · Frente E

## `TelemetryPipeline.SaveLearned` aloca 72 B no primeiro stop com `store == null`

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

## Rodada 1: `ProfileStore.UpdateLearned(SessionInfo info, ...)`

Nova sobrecarga (a de chave continua, contrato da Onda 0): cria o perfil a partir de `info` quando o arquivo não existe,
senão se comporta como a de chave. A integração troca a chamada em `TelemetryPipeline.EnqueueLearned` para
`store.UpdateLearned(ctx.Info, pitEntryPct, pitLossSec)` (e `InstallSavedProfile(ctx.ProfileKey, doc)` continua igual).
