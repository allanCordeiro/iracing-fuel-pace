# Paradas: correções da corrida de Daytona (2026-12-22)

Feedback da corrida de 1 h em Daytona Road, BMW M8 GTE, tanque de 46 L, 35 voltas, build 0.1.0+87 (PR #7, c12eaaa). Fontes:
`feedback/2026-12-22/` (o pacote e a `.ibt` da corrida). O replay do pipeline reproduz tudo o que está abaixo.

## Por quê

O piloto queria fazer uma parada só. O overlay mandou parar cedo, nunca ofereceu a parada única (que era possível com
~2% de economia), mostrou "sobra" e "falta" de mesmo tamanho na página 1 e deu dois números diferentes para "quanto pôr".
Ele leu o número menor (`FIM: FALTAM 3.2`), pôs 2 L e ficou sem combustível na última volta.

| Fato | Valor |
|---|---|
| Consumo real, stint 1 (voltas 1–15) | 2.63 L/v (2.55–2.75) |
| Baseline do treino | 2.90 L/v → `mín possível` 2.73 L/v |
| Uma parada (box na 17, tanque cheio) | stint 1 a 2.57 L/v, stint 2 a ~2.51 L/v: ~2% de economia |
| Box escolhido na largada (MÉD 2.90) e mantido fixo | volta 15, com folga de ~4.4 L no box (1–2 voltas a mais) |
| Página 1, stint 2 | `FOLGA ATÉ O BOX +4.6 L` e `FIM: FALTAM 4.6 L` ao mesmo tempo |
| 2ª parada (fim da volta 33) | `FIM: FALTAM 3.2 L` na P1, `PRÓX: 6 L` na P2; ele pôs 2 L (de 2.5 para 4.5 L), a volta do pit gastou 2.88 L e faltou ~1 L na última volta |

## Causas

1. **Limite de economia velho.** `FeasibleMinL = min(baseline.Mean × (1 − s), baseline.Min)` usa só o treino
   (`FuelStrategyEngine`). Na corrida o piloto andou abaixo do "mínimo possível" a prova toda. A página 2 marcou
   `−1 PARADA ✗` e o planejador não aceita alvos abaixo de 2.73.
2. **Box fixo no stint** (PRD v3.1 §4.3). O `X` foi calculado na largada com a média do treino e ficou fixo, e ele só se
   move para baixo (V31-7).
3. **Não há meta de paradas.** O plano sempre enche o tanque e esgota o combustível na média atual. Tirar uma parada era
   só uma informação na página 2 (§6.2, §11).
4. **Dois números para a mesma pergunta.** `FIM: FALTAM` é o `Need` sem margem. O `PRÓX` é o `Need` + 1 volta, limitado
   ao espaço livre no tanque. A volta do pit gasta mais que a média.

## Decisões do Allan (2026-12-22)

- O box é refeito a cada volta, **menos quando ele escolhe a volta** (±1). Nesse caso fica fixo até "voltar ao automático".
- O overlay **escolhe sozinho** fazer uma parada a menos.
- A página 1 aprovada como no esboço abaixo: sem `FOLGA ATÉ O BOX` e sem `FIM: FALTAM`; a linha `NO BOX` tem o mesmo
  número do `PRÓX`.

## Abordagens consideradas (meta de paradas)

- **A (escolhida): meta P−1 quando o consumo para isso está dentro do limite factível** (o `maxSavingFraction` da
  config, hoje 6%, sobre o limite atualizado pela corrida). Usa a regra de "possível" que o overlay já tem em todo lugar,
  e o piloto ajusta o limite no app.
- B: meta P−1 só com economia ≤ metade do limite (3%). É mais conservadora, mas cria um segundo limiar que o piloto não
  enxerga, e em Daytona teria funcionado do mesmo jeito.
- C: um botão "1 parada / 2 paradas". O Allan preferiu o automático.

## Design

### D1. Limite factível pela corrida (engine, vale também no modo corrida)

`feasible = min(baseline.Mean × (1 − s), baseline.Min, raceMean × (1 − s))`. `raceMean` é a média do stint atual
com **≥ 3 voltas válidas** (o `StintTracker` ainda não expõe a contagem de válidas, só `LapsDone`; expor). Senão, é a
média do stint anterior desta prova (`PreviousStintMeanL`), para o limite não voltar ao do treino nas 3 primeiras voltas
de cada stint. Sem nenhum dos dois, fica de fora. O terceiro termo só afrouxa o limite, nunca
aperta (decisão do Claude: aumentar o limite por causa de um stint com tráfego seria uma mudança de comportamento que
ninguém pediu). Sem baseline continua `NoBaseline`.

### D2. Box refeito a cada volta (`StintPlanner`)

- Em toda passagem pela linha fora do INATIVO, com `X` automático (não manual), o `X` vira o valor automático. A
  passagem conta como plano novo (`NewPlan`) só se o `X` mudou.
- No meio da volta o `X` não muda, menos pelas regras que já existem (volta de saída provisória, V31-7, `X` que passou,
  comandos).
- Com o `X` manual (±1), nada muda: fixo até `auto`. Um ±1 depois da volta de saída também deixa o `X` manual.
- O cálculo do valor automático passa a usar o consumo do plano `c` (D3) no lugar do `MÉD`.

### D3. Meta de uma parada a menos (`StintPlanner`)

No modo com paradas, com `Lr` (até a bandeirada), `U`, `usable = C − res` e `MÉD` conhecidos:

- `P = ceil(max(0, Lr × MÉD − usable) / U)` (a mesma conta do `RaceOutlook`).
- Com `P ≥ 2`: `c₋₁ = (usable + (P − 1) × U) / Lr`. **A meta é P − 1** quando `Round2(c₋₁) ≥ Round2(limite)`. Com P = 1
  isso seria a própria volta ao modo corrida, que já existe.
- Consumo do plano: `c = c₋₁` com a meta P − 1, senão `c = MÉD`.
  `X = LapAtual + floor(usable / c − (pitEntry − LapDistPct))`, e o `MinBoxLap` continua valendo.
  Com consumo constante, o box na última volta que `c` cobre é exatamente a abertura da janela para P − 1 paradas.
- O engine continua recebendo `L_rest = Lr_stint`, e o alvo é `usable / Lr_stint ≥ c`. Acima do alvo, a página 1 fica
  VERMELHA com `ECONOMIZE x L/v`, como hoje.
- **Histerese:** a meta P − 1 é decidida nas passagens pela linha. Ela cai quando `c₋₁` fica abaixo do limite por uma
  volta inteira (mesma regra de posição `Lap + LapDistPct` do `UpdateMode`). Ao cair, o `X` volta ao cálculo com o
  `MÉD` e a pílula `BOX ↓` aparece até a próxima passagem.
- O `X` manual também não muda com a meta.
- O `StopsState` ganha `GoalStops` (as paradas do plano: P ou P − 1) e `PlanFuelL` (`c`), para a página 1, a página 2,
  o log e o replay.

### D4. Página 1 no modo com paradas

```
█ [OK] BOX EM 3.4 v            +1 v −0.05 █   F1 (vermelho: ECONOMIZE 0.06 L/v; NÃO FACTÍVEL como hoje)
   ◄──────────┼▮╎──────────►
   VOLTA 2.37   ÚLT 2.38   MÉD 2.37
   ────────────────────────────────
   12.3 L · [BOX] em 3.4            ALVO 2.51
   NO BOX: PÔR 6 L · ÚLTIMA PARADA             (âmbar, linha própria)
```

- F1 no AZUL do modo com paradas: `OK` + `BOX EM {N.N} v`. São as mesmas voltas do chip `[BOX] em`, arredondadas para
  cima a 0,1. Sai o `FOLGA` / `ATÉ O BOX`. No modo corrida continua `OK FOLGA x L`.
- A linha `FIM: FALTAM` (o `EndShortL`) é substituída pela linha `NO BOX`, em âmbar, no mesmo lugar e com a mesma altura,
  sempre que o modo com paradas tem uma próxima parada (AZUL ou VERMELHO):
  - próxima parada é a última e o splash cabe: `NO BOX: PÔR {N} L · ÚLTIMA PARADA`, com `N` = o `PRÓX` da página 2
    (inteiro, para cima). `~` sob amarela, como antes;
  - senão: `NO BOX: CHEIO · MAIS {k}`, com `k` = as paradas da meta depois desta. Com `k = 0` (o splash não cabe no
    espaço livre e enche o tanque): `NO BOX: CHEIO · ÚLTIMA PARADA`.
- Os textos exatos podem ser encurtados pelo construtor se não couberem nos 12 px da largura. A ordem das informações
  não muda.

### D5. Página 2 e `RaceOutlook` seguem a meta

- O `PRÓX` usa as paradas da meta: `GoalStops ≥ 2` → `CHEIO`; `GoalStops = 1` → `Need + margem × MÉD`, limitado ao
  espaço livre no tanque estimado no box. Limitado quer dizer `CHEIO`, porque o tanque enche. O mesmo valor alimenta
  a linha `NO BOX` (D4): um número só.
- Com a meta P − 1, a linha L2 ganha o prefixo `META` (`META −1 PARADA 2.54 −3% ✓`), para a página 2 dizer que o plano
  já é esse. L1 continua `PARADAS {P} ({P_exato})`.
- O espaço livre no box passa a usar o consumo do plano `c`: `cap − max(0, C − Lr_stint × c)`.

### D6. Diagnóstico

O `LapPlan` ganha `goalStops`, `planFuelL` e `nextL` (o número da linha `NO BOX`, ou −1 para `CHEIO`). O replay imprime
os três.

## Testes

- Unitários (TDD) para cada parte: o limite com ≥ 3 voltas; o `X` refeito na linha e mantido no manual; a meta P − 1 e a
  sua queda com histerese; a linha `NO BOX` nos três textos; o `PRÓX` igual ao `NO BOX`; L2 com `META`.
- **Regressão em Daytona** (`SkipUnless` o arquivo `feedback/2026-12-22/*.ibt`, que tem 265 MB e não vai para o git). O
  replay da corrida tem que mostrar: meta de 1 parada a partir da volta 4 com o box em ≥ 17; o `X` em 33 antes do fim da
  volta 32 no stint 2; na parada da volta 33, `NO BOX: PÔR 6 L`; nenhum `FOLGA ATÉ O BOX`.
- Previews da página 1 (o `FuelPace.Preview`) atualizados para o novo F1 e a linha `NO BOX`.

## Fora do escopo

- Duas paradas a menos de uma vez (a meta desce uma parada de cada vez, e o plano é refeito a cada volta).
- O primeiro giro da largada mostrando `NÃO FACTÍVEL / PIT` antes de o modo com paradas entrar (histerese de 1 volta).
  Fica anotado para o próximo feedback.

## Para o construtor

Atualizar o PRD v3.1 (§4.3, §5, §6.1–6.3) e o `docs/v3.1/decisoes.md` com as decisões acima, o `CHANGELOG.md` e o
`docs/feedback/2026-12-22.md` (o caso, as causas, os testes e o build). Os nomes de campos e os textos exatos ficam
com ele, respeitando o desenho da página.
