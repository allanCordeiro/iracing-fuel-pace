# Decisões da frente B (display, layouts e preview)

- Compacto e inativo → continuam com laps inteiras (`dá 25 v`) → o PRD §3 só fala do F4 completo e os mocks v3 do compacto não mudam; os minutos usam o piso inteiro.
- F4 com decimais não cabe a 12 px nos valores do mock (`74.0 L · dá 31.0 v · faltam 32.0 … ALVO 2.30`) → três tamanhos: 12 px, 10.56 px (×0.88) e o fator do template mais largo (`100.0 L · dá 99.9 v · faltam 999.9`) → V3-7 vale com os valores mais largos sem a tela do mock cair a 9.6 px.
- `RaceView.MinusOnePct` → o `RaceOutlook.MinusOnePct` é a economia positiva da fórmula do PRD §6.2; a view guarda o negativo (`−8`) → mesma convenção do complemento vermelho. `+x%` se o alvo for maior que a MÉD.
- `sobra x L` (P = 0) → arredondado a 0.1 mais próximo, não negativo → concorda com o `OK FOLGA` da P1.
- Janela aberta → `WindowOpen` do outlook, ou `WindowOpensIn == 0` ou < −1 (o −1 é "desconhecido") → o contrato não separa "aberta com X ≤ 0" de "sem dado".
- L2 "vale a pena?" → desenhada só se couber (9 px, à esquerda da marca) → o painel tem 4 linhas fixas e 300 px.
- P2 pill → sem a bolinha vermelha → a bolinha é a do REC; o mock com `●` ficaria ambíguo.
- L3 e L4 em runs (`JANELA` + `7–25 v`, `PRÓX:` + `CHEIO`) → rótulo pequeno + valor mono, como o F3; a linha aberta encolhe se não couber.
- RaceLayout sem cromo de edição → o modo edição mostra a P1.
- Previews v3 regenerados (`docs/v3/preview`) → os decimais mudam o F4; `Committed_previews_match_the_generator` exige.
- `TargetIsEstimate` no modo com paradas (concern da Onda 0) → não tratado no builder; segue o motor.
