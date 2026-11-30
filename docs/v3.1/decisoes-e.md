# Decisões · Frente E (aprendizado de pit)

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
