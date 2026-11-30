# Decisões da frente B (display, layouts e preview)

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
