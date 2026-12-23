# PRD v3.1 (diferencial): provas com paradas, duas páginas

> **Produto:** FuelPace · **Autor:** Allan · **Data:** 2026-11-29 · **Status:** aprovado para execução (2026-11-29)
>
> **Base:** este documento é um **delta** sobre o `docs/PRD-v3-leitura-rapida.md` (v3), que por sua vez é delta sobre o `docs/PRD.md` (v2.1). O que não for citado aqui continua valendo como está na v3 e na v2.1.
>
> **Como ler:** cada seção diz o que **acrescenta**, **altera** ou **reverte** na v3/v2.1. Itens marcados *(decisão do Claude)* foram escolhas de projeto, não pedidos do Allan, e podem ser revistos. Itens marcados *(decisão do Allan, data)* foram decididos pelo Allan durante a execução (2026-11-29/30) e prevalecem sobre o texto original.
>
> **Execução:** o plano é `docs/superpowers/plans/2026-11-29-fuelpace-v3.1-paradas.md`; as decisões de implementação ficam em `docs/v3.1/decisoes*.md`.

---

## 1. Motivação

Feedback das provas de 2026-11 com a v3:

1. **A leitura melhorou**: ficou mais fácil ver o overlay e decidir. O layout da v3 fica como base.
2. **Voltas inteiras atrapalham.** "dá 2 v" não diz se são 2,8 voltas (vale economizar 0,2 para chegar a 3) ou 2,1 voltas (não tem jeito). Precisa de decimal.
3. **O símbolo de pit deve mudar de cor** conforme o fim do stint se aproxima, para mostrar a janela de forma visual.
4. **Ponto principal: numa prova de 12h, o overlay ficou quase inútil.** Ele fica em `PIT` o tempo todo. Existe o modo stint, mas o piloto não conseguiu usá-lo durante a prova.

**Causa do item 4:** o `ALVO = (C − res) / L_rest` da v2.1 mede "chegar à bandeirada sem parar". Numa prova de 12h, `L_rest` está na casa das centenas de voltas, então o alvo fica sempre abaixo do `limite_factível` e o estado fica permanentemente em NÃO FACTÍVEL. O modo stint resolveria, mas exige digitar o tamanho do stint, e isso ninguém faz no meio da prova.

**O que muda na pergunta:** numa prova com paradas, a pergunta deixa de ser "chego ao fim sem parar?" e passa a ser:
- **no stint:** "chego à volta de box planejada? Dá para esticar uma volta?"
- **na prova:** "quantas paradas ainda faltam? Vale economizar para tirar uma?"

## 2. Escopo

### Entra na v3.1
- Decimal nas voltas (§3).
- **Modo com paradas**, que liga sozinho (§4).
- **Página 1 · Stint**: alvo automático até a volta de box, ajuste de ±1 volta e chip `BOX` que muda de cor (§5).
- **Página 2 · Prova**: paradas, economia para tirar uma parada, janela, quanto abastecer na próxima parada e consumo por stint (§6).
- **Troca de página** por botão no volante, por atalho e automaticamente no pit e sob amarela (§7). Isso traz o CFG-09 (botões do volante) da Fase 2 para a v3.1.

### Fica fora da v3.1
- **Compartilhamento entre os apps do time.** O iRacing só entrega o `FuelLevel` a quem está pilotando, e as ferramentas que mostram o combustível do colega usam servidor (RaceLab, DRE, iOverlay). Fica para uma versão futura (v3.2). A regra "tudo local e offline" da v2.1 continua valendo.
- **Consumo por piloto do time.** Sem compartilhamento, o app só mede os stints de quem está com ele aberto e pilotando. A v3.1 mostra o consumo **por stint** do próprio piloto.
- Fora do carro (espectador ou colega de time pilotando), o overlay fica **INATIVO**, como na v2.1. *(decisão do Claude)*
- Troca de pneus, fair share de tempo por piloto e estratégia de pneus.

### Não muda
- Nenhuma fórmula do `FuelStrategyEngine` (`ALVO`, `consumo_ref`, `limite_factível`, estados, histerese de 1,5 s, comparação nos valores arredondados a 0,01). A v3.1 acrescenta um planejador por cima, que só **escolhe o `L_rest`** que o engine recebe (§4.3), usando o modo stint que a v2.1 já tem.
- Captura, baseline, ritmo do líder, layout das faixas F1 a F4 da v3, paleta, desempenho.

## 3. Voltas com decimal (reverte a V3-D4 da v3)

| Campo | v3 | v3.1 | Arredondamento |
|---|---|---|---|
| `dá N v` | `floor((C − res) / MÉD)`, inteiro | `(C − res) / MÉD` com 1 casa | **para baixo** a 0,1 (31,07 → `31.0`) |
| `faltam` | `ceil(Lr)`, inteiro | `Lr` com 1 casa | **para cima** a 0,1 (31,02 → `31.1`) |
| `box em` (novo, §5) | — | `Lr_stint` com 1 casa | **para cima** a 0,1 |

Os dois arredondamentos são conservadores: a autonomia nunca aparece maior do que é, e o que falta nunca aparece menor. Assim, "dá 31.0 · faltam 31.1" já mostra que não fecha.

O critério V3-7 (texto não ultrapassa a borda) passa a valer com os valores mais largos `dá 99.9 v`, `faltam 999.9` e `box em 99.9`.

**Textos do F4 com decimal** *(decisão do Allan, 2026-11-30)*: com decimais, `dá` e `faltam` não cabem juntos a 12 px. A fonte do F4 fica **sempre em 12 px** (sem tamanho intermediário) e os textos encurtam:
- modo corrida: `{COMB} L·{N.N} v·falta {N.N}` (sem `dá`, sem espaços em volta dos pontos; `stint {N.N}` no lugar de `falta` no modo stint manual);
- PIT (NÃO FACTÍVEL): duas linhas, `{COMB} L·{N.N} v` e, embaixo, `falta {N.N}`;
- modo com paradas: `{COMB} L · [BOX] em {N.N}`, **sem `dá`** (§5).

O caso mais largo, `100.0 L·99.9 v·falta 999.9` com `~2.30` à direita, cabe em 12 px. Vocabulário: o painel compacto e o inativo continuam com voltas inteiras (`dá 25 v`); a P2 usa `faltam` (`faltam 652 L`); o F4 usa `N.N v·falta N.N`.

## 4. Modo com paradas (novo)

### 4.1 Quando liga
- **Modo corrida** (comportamento da v3): enquanto chegar à bandeirada sem parar for possível, isto é, enquanto o estado do engine com `L_rest` até a bandeirada for AZUL ou VERMELHO.
- **Modo com paradas:** quando esse mesmo estado for **NÃO FACTÍVEL e continuar assim por uma volta completa**.
- Volta ao modo corrida quando o estado até a bandeirada voltar a ser factível e continuar assim por uma volta completa. Isso acontece no último stint ou depois de uma amarela longa.
- Configuração CFG-V31-01: `automático` (padrão) ou `desligado` (comportamento da v3).

A histerese de uma volta é uma *(decisão do Claude)*, para o modo não ficar alternando quando o caso está no limite.

Isso vale para qualquer prova com parada obrigatória por combustível, de 1h a 24h, e não só para "endurance".

### 4.2 Notação

| Símbolo | Definição |
|---|---|
| `cap` | capacidade utilizável do tanque na sessão: `DriverCarFuelMaxLtr × DriverCarMaxFuelPct` do YAML (confirmar os nomes no YAML real; CAP-09 já guarda o tanque) |
| `U` | `cap − res`: combustível utilizável num tanque cheio |
| `Lr` | voltas até a bandeirada (fracionadas, §7.3 da v2.1, sem mudança) |
| `MÉD` | média móvel do stint (v2.1). Antes de 2 voltas no stint: média do stint anterior desta prova; sem stint anterior, baseline |
| `Need` | combustível que ainda falta comprar até o fim: `max(0, Lr × MÉD − (C − res))` |
| `P_exato` | `Need / U`: tanques cheios necessários |
| `P` | `ceil(P_exato)`: paradas mínimas, supondo que cada parada enche o tanque |

**Hipótese:** toda parada enche o tanque, exceto a última, que abastece só o necessário (§6.3). O planejamento usa `MÉD`, e não a projeção da volta, para que o número de paradas não oscile durante a volta.

### 4.3 Planejador de stint (`StintPlanner`, novo)
- A **volta de box `X`** é a volta em cuja passagem pela entrada do pit o piloto vai parar. Enquanto a posição da entrada do pit não for aprendida (§9), considera-se a linha de chegada.
- `Lr_stint = (X − LapAtual) + (1 − LapDistPct)`: voltas daqui até o box.
- **Valor automático:** o maior `X` que cabe no tanque: `X = LapAtual + floor(dá − (1 − LapDistPct))`, com `dá = (C − res) / MÉD`.
- **Quando é calculado** *(Allan, 2026-12-22: refeito a cada volta)*: ao entrar no modo com paradas, na largada, na primeira passagem pela linha depois de sair do pit com reabastecimento (`FuelLevel` subiu mais de 0,05 L no pit road) e **em toda passagem pela linha** fora do INATIVO, enquanto o `X` for automático. Assim o box acompanha o combustível que o piloto realmente gastou (em Daytona, o `X` escolhido na largada com a média do treino ficou 1–2 voltas cedo). No meio da volta o `X` não muda, menos:
  - quando o piloto pressiona **+1 volta / −1 volta** (§7.2). Um `X` manual fica fixo, também nas passagens pela linha, até "voltar ao automático" ou uma parada com reabastecimento;
  - quando o estado do engine fica NÃO FACTÍVEL com o `X` atual (o piloto gastou mais do que podia): `X` cai automaticamente para o maior valor factível, e a pílula `BOX ↓` aparece por uma volta. *(decisão do Claude)*
- **Meta de uma parada a menos** *(Allan, 2026-12-22: "pode escolher sozinho")*: com `P ≥ 2` e o `Lr` até a bandeirada conhecido, o planejador planeja `P − 1` paradas quando `ALVO_{P−1}` (§6.2) arredondado é ≥ `limite_factível` **e** existe uma volta de box inteira que mantém os dois lados no limite: a volta de abertura da janela para `P − 1` paradas com o alvo do stint factível, ou a última volta que `c` cobre com as `P − 1` paradas seguintes factíveis *(decisão do Claude, pelo replay de Daytona)*. O consumo do plano é `c = ALVO_{P−1}` com a meta, senão `c = MÉD`.
  - Com a meta, `X` vai para a volta de abertura da janela para `P − 1` paradas (a volta depois da última que `c` cobre) quando ela é factível e pede menos do stint mais apertado (o deste stint até o box ou o dos seguintes), senão para a última que `c` cobre. Parar uma fração de volta cedo pode deixar combustível que o tanque cheio não guarda, mas a economia não vai toda para um stint quando a outra volta mantém os dois no limite.
  - A página 2 e a linha `NO BOX` contam a meta para o `P` do momento: no meio da volta o `P` pode mudar; a meta continua `P` ou `P − 1`, nunca menos paradas que `P − 1`.
  - A meta é decidida nas passagens pela linha. Ela cai depois de uma volta inteira fora de alcance (com folga de 0,1 volta para onde a linha é amostrada): `X` volta ao cálculo com o `MÉD` e a pílula `BOX ↓` aparece até a próxima passagem. Um `X` manual não muda com a meta.
- **Limite factível pela corrida** *(Allan, 2026-12-22)*: `limite_factível = min(MÉD_baseline × (1 − s), mín_baseline, MÉD_corrida × (1 − s))`. A `MÉD_corrida` é a do stint com pelo menos 3 voltas válidas, senão a do stint anterior. O termo só afrouxa o limite (em Daytona, o piloto andou a corrida inteira abaixo do "mínimo possível" do treino).
- O `+1` só é aceito se o novo `ALVO` for ≥ `limite_factível`. Senão, o comando é ignorado e a pílula `MÁX` aparece por 2 s.
- **Último stint** *(decisão do Allan, 2026-11-30)*: `box em` nunca passa de `faltam`. `Lr_stint` é limitado ao `Lr` até a bandeirada (no alvo, no `+1 v` e na queda automática); o `X` fica onde está. Um `+1` que levaria a volta de box para depois da bandeirada é recusado com `MÁX`.
- **±1 na volta de saída** *(decisão do Allan, 2026-11-30)*: depois de uma parada com reabastecimento, um ±1 antes da primeira passagem pela linha congela o `X` como manual. A passagem pela linha não o recalcula; só o comando "voltar ao automático" devolve o `X` automático.
- No modo com paradas, o engine recebe `L_rest = Lr_stint`, pelo modo stint que a v2.1 já tem (§7.3 da v2.1). As fórmulas não mudam. Por isso, nesse modo, a F1 **nunca mostra `PIT FALTAM`**.

## 5. Página 1 · Stint (altera a §4 e a §5 da v3, no modo com paradas)

No modo corrida, a página 1 é exatamente a tela da v3, com o decimal da §3.

No modo com paradas:

```
┌──────────────────────────────────────────┐
│█ [OK] BOX EM 41.0 v           +1 v −0.05 █│  F1
│   ◄──────────────┼▮╎────────────────►    │  F2 (centro = ALVO do stint)
│   VOLTA 2.37   ÚLT 2.38   MÉD 2.37       │  F3
│  ─────────────────────────────────────── │
│   98.0 L · [BOX] em 41.0         ATÉ 2.38 │  F4
│  NO BOX: PÔR 6 L · ÚLTIMA PARADA         │  linha NO BOX (âmbar)
└──────────────────────────────────────────┘
                                ● REC 4/9  JANELA
```

| Elemento | Conteúdo |
|---|---|
| F1 | mesmos estados e regras da v3 (AZUL `OK FOLGA`, VERMELHO `ECONOMIZE`), calculados com `L_rest = Lr_stint` |
| F1 no AZUL *(Allan, 2026-12-22; substitui o `FOLGA` / `ATÉ O BOX` de 2026-12-19)* | `OK BOX EM {N.N} v`: as mesmas voltas do chip `[BOX] em`, arredondadas para cima a 0,1. Uma folga em litros até o box se lia como folga até a bandeirada. No modo corrida continua `OK FOLGA x L` |
| Linha `NO BOX` *(Allan, 2026-12-22; substitui o `FIM: FALTAM` de 2026-12-19)* | embaixo do F4, em âmbar, no AZUL e no VERMELHO, sempre que há uma próxima parada: `NO BOX: PÔR {N} L · ÚLTIMA PARADA` (o splash final, `N` = o `PRÓX` da página 2, `~` sob amarela), `NO BOX: CHEIO · MAIS {k}` (`k` = as paradas da meta depois desta, mais uma com a pílula `+1 PARADA`) ou `NO BOX: CHEIO · ÚLTIMA PARADA`. Um número só para "quanto pôr": em Daytona o piloto leu `FIM: FALTAM 3.2` (sem margem), pôs 2 L e ficou sem combustível. Com os litros mais largos (`~999 L`) a 1x, o texto encurta para `· ÚLTIMA` |
| F1, complemento no AZUL (novo) | `+1 v −{d}`: quanto baixar por volta para esticar o stint uma volta. `d = ref − (C − res) / (Lr_stint + 1)`, com 2 casas. Só aparece se `(C − res) / (Lr_stint + 1) ≥ limite_factível` |
| F2 | igual à v3, com o centro no `ALVO` do stint |
| F4 | `{COMB} L · [BOX] em {N.N}` e `ATÉ/ALVO {A}` à direita, sempre a 12 px, sem `dá` *(decisão do Allan, 2026-11-30; §3)*. O chip `[BOX]` ocupa o lugar de `faltam` |
| Pílula `JANELA` (nova) | aparece quando a janela de pit está aberta (§6.3) |
| Pílula `PIT? AMARELA` (nova) | aparece sob caution com a janela aberta |
| Pílula `+1 PARADA` (nova) | aparece quando o `X` escolhido cai antes da abertura da janela (parar ali acrescenta uma parada) |

### 5.1 Chip `BOX` (feedback 3)

| Nível | Condição | Visual |
|---|---|---|
| Neutro | `Lr_stint > 3` | texto `BOX` em `#D5DAE0`, fundo `rgba(255,255,255,0.14)` |
| Âmbar | `1 < Lr_stint ≤ 3` | selo `#D4901F`, texto `#0E1013` |
| Vermelho | `Lr_stint ≤ 1` (esta volta) | selo `#C7362F`, texto `#F2F4F7`, e o texto vira `BOX esta volta` |

Os limites de 3 e 1 volta e o tom do âmbar são *(decisão do Claude)*. Calibrar em pista. Continua sem animação nem piscar (regra da v2.1).

## 6. Página 2 · Prova (nova)

Mesmo painel de ~300 × 120 px, com as mesmas fontes, paleta e opacidade. Quatro linhas:

```
┌──────────────────────────────────────────┐
│ PARADAS 7 (6.6)            faltam 652 L  │  L1 · 21 px / 12 px
│ −1 PARADA  2.19  −8%                  ✗  │  L2 · 15 px
│ JANELA 7–25 v              PRÓX: CHEIO   │  L3 · 13 px
│ STINTS 2.37 · 2.41 · 2.39*               │  L4 · 12 px
└──────────────────────────────────────────┘
                                      ● P2
```

### 6.1 L1 · Paradas
- `PARADAS {P} ({P_exato})`, com `P_exato` arredondado **para cima** a 0,1. A parte decimal mostra quanto falta para tirar uma parada, na mesma lógica do decimal das voltas.
- `faltam {Need} L`, arredondado para cima (inteiro).
- Com `P = 0`: `SEM PARADA` e `sobra {(C − res) − Lr × MÉD} L`.

### 6.2 L2 · Economia para tirar uma parada
- Consumo necessário: `ALVO_{P−1} = (C − res + (P − 1) × U) / Lr`, 2 casas.
- Porcentagem: `round(100 × (MÉD − ALVO_{P−1}) / MÉD)`.
- Marca `✓` em azul (`#6AAEFF`) se `ALVO_{P−1} ≥ limite_factível`; senão `✗` em cinza (`#A9B2BD`). A linha inteira fica cinza quando é `✗`.
- **Vale a pena?** (só com `✓` e se houver dados): `ganha {pitLoss} s · custa ~{c} s`, com `c = b × (MÉD − ALVO_{P−1}) × Lr` (`b` é a inclinação da regressão consumo × tempo da §6.4 da v2.1). Sem `fuelVsTime` ou sem `pitLoss` aprendido (§9), só o `✓`.
- Some com `P = 0`.

Quando o planejador já planeja uma parada a menos (§4.3, *Allan, 2026-12-22*), a linha ganha o prefixo `META` (`META −1 PARADA 2.54 −3% ✓`): o plano já é esse, não é só uma informação.

### 6.3 L3 · Janela de pit e próxima parada
- **Janela**, contada em voltas a partir de agora:
  - abre em `ceil(Lr − P × U / MÉD)`: antes disso, parar acrescenta uma parada;
  - fecha em `floor(dá − (1 − LapDistPct)) + 1`: a última volta que o tanque cobre.
  - Formato `JANELA {abre}–{fecha} v`. Aberta: `JANELA ABERTA · fecha em {n} v`. Com a abertura ≤ 0, a janela já está aberta.
- **Próxima parada:**
  - Conta as paradas da meta (§4.3) *(Allan, 2026-12-22)*, nunca mais que `P`.
  - Meta ≥ 2: `PRÓX: CHEIO`.
  - Meta = 1 (próxima é a última): `PRÓX: {ceil(Need + margem × MÉD)} L`, com margem padrão de 1 volta (CFG-V31-04). Esse é o splash final. Se ele não cabe no espaço livre no tanque estimado na volta `X` (calculado com o consumo do plano `c`), o tanque enche: `PRÓX: CHEIO`.
  - O mesmo número vai para a linha `NO BOX` da página 1 (§5).

### 6.4 L4 · Consumo por stint
- `STINTS` com o `L/v` médio das voltas válidas dos últimos 4 stints desta prova, da esquerda para a direita, e o atual marcado com `*`.
- Mantido em memória durante a sessão. Não é persistido. *(decisão do Claude)*

### 6.4b Tempo da parada *(pedido do Allan, 2026-12-01)*
- Etiqueta discreta à esquerda da linha das pílulas, embaixo do painel: texto cinza (`#A9B2BD`), 10 px, peso normal, fundo do painel. Segundos inteiros.
- **Previsão da próxima parada** (quando o perfil tem `pitLaneLossSec`, `pitServiceSec` e `refuelRateLps`, §9, e há uma próxima parada): `PARADA ~+{total} s · box {box} s`, com
  - `box = pitServiceSec + litros / refuelRateLps`, e `litros` = o `PRÓX` (splash) ou, com `PRÓX: CHEIO`, o espaço livre no tanque estimado na volta `X`;
  - `total = pitLaneLossSec + box`: o que a parada custa a mais que duas voltas normais.
  - Sem espaço ao lado das pílulas, perde o `· box {box} s`.
- **Senão**, a perda medida: `PARADA +{pitLoss} s` (sempre que o perfil tem `pitLossSec`, em qualquer modo e mesmo com os outros números em `—`).
- Sem nada aprendido, não aparece. Nunca encosta nas pílulas de status (`P2`, `JANELA`, `PIT? AMARELA`) nem muda a altura da página.
- O "vale a pena?" da §6.2 passa a usar `ganha = pitLaneLossSec + pitServiceSec` quando conhecidos: tirar uma parada economiza o pit lane e o serviço, mas o combustível entra do mesmo jeito nas outras.

### 6.5 Estados
- Página 2 no modo corrida: L1 `SEM PARADA · sobra x L`, L3 e L4 continuam aparecendo, L2 some.
- Sem baseline nem `MÉD`: os números ficam `—` e a página continua acessível.
- Com `t_L` estimado (caution): `~` nos números que dependem de `Lr`, como na v3.
- **No pit road** (DP4) *(decisão do Allan, 2026-11-29/30)*: a P2 aparece normal, sem esmaecer e sem o auto-hide, mesmo com o engine INATIVO, para conferir `PARADAS` e `PRÓX` no box. Isso vale **só com o piloto no carro**. Fora do carro (garagem, espectador, colega pilotando) tudo fica INATIVO, como na v3, e o pit road do colega não troca a página.

## 7. Troca de página e comandos (novo; traz o CFG-09)

### 7.1 Regras
- **Manual:** botão no volante ou atalho alterna entre P1 e P2 a qualquer momento.
- **Automática** (CFG-V31-02, cada regra pode ser desligada):
  - entrar no pit road → P2; sair do pit road → P1, exceto sob caution: saindo do pit road com a caution ainda ativa, a P2 fica até a bandeira verde *(decisão do Allan, 2026-11-30)*;
  - início de caution → P2; bandeira verde → P1.
- A troca manual vale até o próximo gatilho automático.
- Pílula `P2` enquanto a página 2 estiver na tela.

### 7.2 Comandos

| Comando | Atalho padrão | Botão do volante |
|---|---|---|
| Alternar página | `Ctrl+Shift+P` | sem padrão (aprender) |
| +1 volta no stint | `Ctrl+Shift+↑` | sem padrão |
| −1 volta no stint | `Ctrl+Shift+↓` | sem padrão |
| Voltar o `X` ao automático | `Ctrl+Shift+0` | sem padrão |

- Configuração tipo "aprender": o piloto clica no campo e aperta o botão. Grava o GUID do dispositivo e o índice do botão.
- Ler os botões não pode interferir no iRacing: só leitura, sem exclusividade, em thread própria a no máximo 60 Hz, sem alocação no loop. A escolha da API (DirectInput, RawInput ou `Windows.Gaming.Input`) fica com quem implementar, desde que respeite isso.
- No Settings, um aviso: use botões que não estejam mapeados no iRacing.

## 8. Configurações (altera a §7 da v3)

| ID | Configuração | Padrão |
|---|---|---|
| CFG-V31-01 | Modo com paradas: automático / desligado | automático |
| CFG-V31-02 | Página 2 automática: no pit road · sob caution (dois toggles) | ligados |
| CFG-V31-03 | Botões e atalhos dos 4 comandos (§7.2) | atalhos da tabela |
| CFG-V31-04 | Margem do splash final, em voltas | 1 |
| CFG-V31-05 | Capacidade do tanque: automática (YAML) / manual (L) | automática |
| CFG-V31-06 | Limites do chip BOX (âmbar / vermelho, em voltas) | 3 / 1 |

## 9. Persistência e valores aprendidos

- `settings.json` passa para `schemaVersion: 3`, com migração automática da v2 (mesmas regras da §9 da v3).
- Os perfis (`profiles/*.json`) ganham campos **opcionais**, compatíveis com perfis antigos:
  - `pitEntryPct`: `LapDistPct` em que o `OnPitRoad` liga, aprendido na primeira parada. Deixa `Lr_stint` e a janela mais precisos.
  - `pitLossSec`: média de `(in-lap + out-lap) − 2 × tempo médio de volta` nas paradas registradas. Alimenta o "vale a pena?" da §6.2 e a etiqueta `PARADA +x s` da §6.4b.
  - `pitLaneLossSec`: média por parada de `pitLoss − tempo no box` (pit lane, frenagem, entrada e saída do box).
  - `pitServiceSec`: média por parada de `tempo no box − tempo abastecendo` (pneus, a parada em si).
  - `refuelRateLps`: litros adicionados ÷ tempo abastecendo, somando todos os abastecimentos vistos no box com o piloto no carro (inclusive de paradas cuja perda foi descartada). Uma troca de piloto não conta: o tanque que o novo piloto vê não é abastecimento.
  - Como `pitLossSec` e `pitEntryPct`, cada sessão regrava os valores com as médias dela.
- Isso **altera** a regra "perfis não mudam" da v3.

## 10. Arquitetura (altera a §8 da v3)

```
FuelPace.Core
├─ Strategy/StintPlanner.cs        ← NOVO · X, Lr_stint, modo corrida/paradas e histerese de 1 volta
├─ Strategy/RaceOutlook.cs         ← NOVO · função pura: Need, P, P_exato, ALVO_{P−1}, janela, PRÓX, stints
├─ Display/GlanceViewBuilder.cs    ← ALTERADO · decimais (§3), complemento +1 v, chip BOX, pílulas novas
├─ Display/RaceViewBuilder.cs      ← NOVO · RaceOutlook → RaceView (struct blittable, sem strings)
├─ Display/GlanceLayout.cs         ← ALTERADO · layout da página 2
├─ Input/CommandRouter.cs          ← NOVO · comandos → página / ±1 volta (puro, testável)
└─ Config/OverlaySettings.cs       ← ALTERADO · §8 e migração v3
FuelPace.Agent
├─ Input/WheelButtonReader.cs      ← NOVO · leitura dos botões (Windows)
└─ Overlay/OverlayRenderer.cs      ← ALTERADO · desenha a P2, o chip BOX e as pílulas novas
FuelPace.Settings                  ← ALTERADO · seção "Provas com paradas" e "Botões"
tools/FuelPace.Preview             ← ALTERADO · gera também p1-stint.svg e p2-prova.svg
```

(Os caminhos reais no repositório estão no plano de execução: o layout, as configurações e o roteamento de comandos ficam no `FuelPace.App`.)

- `StintPlanner` e `RaceOutlook` rodam na thread de estratégia (10 Hz) com **zero alocação**, como o `GlanceViewBuilder` (PERF-03).
- A dirty flag compara `GlanceView` e `RaceView` por valor e redesenha só a página que está na tela (PERF-06 mantida).

## 11. Decisões em aberto e riscos

| # | Tema | Proposta |
|---|---|---|
| V31-D1 | Usar "−1 parada" como meta da página 1 | **Resolvido** *(Allan, 2026-12-22)*: o planejador escolhe sozinho a meta `P − 1` (§4.3). |
| V31-D2 | Combustível do colega quando você está fora do carro | v3.2, com compartilhamento opcional entre os apps do time (desligado por padrão, nada sai do PC sem o piloto ativar). Alternativa offline: estimativa por voltas desde a última parada, marcada com `~`. |
| V31-D3 | Hipótese de tanque cheio em toda parada | Quem faz paradas parciais de propósito vê `P` pessimista. Aceito na v3.1. |
| V31-D4 | `X` fixo durante o stint | **Resolvido** *(Allan, 2026-12-22)*: recalculado a cada passagem pela linha enquanto o piloto não usar ±1 (§4.3). |
| V31-R1 | Nomes `DriverCarFuelMaxLtr` / `DriverCarMaxFuelPct` | Confirmado: o `SessionInfoParser` já lê os dois (`SessionInfo.TankCapacityL`). Se faltarem, usar CFG-V31-05 manual. |
| V31-R2 | Pit entry antes da linha | Até o `pitEntryPct` ser aprendido, `Lr_stint` fica pessimista em uma fração de volta. Aceitável. |
| V31-R3 | Arredondamento na fronteira (ex.: 1,325) | Arredondar a 0,01 em `decimal` ou com tolerância, nunca direto no `double`, para que os testes não dependam do erro de ponto flutuante. |

## 12. Critérios de aceite v3.1

Valem todos os critérios da v3, com o V3-3 atualizado pela §3 (ex.: `C = 74,0`, `MÉD = 2,37` → `dá 31.0 v`; `Lr = 32` → `faltam 32.0`). Os valores abaixo são os da view; no F4 eles aparecem com os textos curtos da §3 (`31.0 v·falta 32.0`; no modo com paradas, sem `dá`).

Fixture: `res = 0,5`, `cap = 100` → `U = 99,5`, `MÉD = ref = 2,37`, `lim = 2,23`, `S = 0,20`, na linha (`LapDistPct = 0`), `LapAtual = 100`.

**V31-1 · Decimal:** `C = 74,0`, `MÉD = 2,37` → `(73,5 / 2,37) = 31,01` → `dá 31.0 v`. `Lr = 31,02` → `faltam 31.1`.

**V31-2 · Página 1 no modo com paradas (`C = 98,0`):**
- `dá 41.1 v` (41,139); `X = 140`; `Lr_stint = 41` → `box em 41.0`, chip neutro.
- `ALVO = 97,5 / 41 = 2,378` → `ATÉ 2.38`; AZUL `OK BOX EM 41.0 v` (até 2026-12-22, `OK FOLGA 0.3 L`: `97,5 − 41 × 2,37 = 0,33`).
- Complemento `+1 v −0.05` (`97,5 / 42 = 2,32`, e 2,32 ≥ 2,23).
- Depois de `+1`: `X = 141`, `ALVO 2.32`, VERMELHO `ECONOMIZE 0.05 −2%`, marcador da barra em +5.
- `+1` de novo: `X = 142`, `ALVO 2.27`, `ECONOMIZE 0.10 −4%`. `+1` mais uma vez: `97,5 / 44 = 2,216 → 2,22 < 2,23` → comando ignorado, pílula `MÁX`.

**V31-3 · Página 2 com várias paradas (`Lr = 300`, `C = 60,0`):**
- `Need = 711,0 − 59,5 = 651,5` → `faltam 652 L`; `P_exato = 6,548` → `PARADAS 7 (6.6)`.
- `ALVO_6 = (59,5 + 597) / 300 = 2,188` → `−1 PARADA 2.19 −8% ✗`.
- Janela: abre em `ceil(300 − 696,5 / 2,37) = ceil(6,12) = 7`; fecha em `floor(25,105 − 1) + 1 = 25` → `JANELA 7–25 v`; `PRÓX: CHEIO`.

**V31-4 · Splash final (`Lr = 60`, `C = 81,0`):** `Need = 142,2 − 80,5 = 61,7` → `PARADAS 1 (0.7)` (0,620 para cima); `ALVO_0 = 80,5 / 60 = 1,342` → `−1 PARADA 1.34 −43% ✗`; janela abre em `ceil(60 − 41,98) = 19` e fecha em `floor(33,97 − 1) + 1 = 33` → `JANELA 19–33 v`; `PRÓX: 65 L` (`61,7 + 2,37 = 64,07`, para cima).

**V31-5 · Troca de modo:** `C = 74,0`, `Lr = 34` → estado até a bandeirada NÃO FACTÍVEL. Durante a primeira volta continua o modo corrida (`PIT FALTAM 2.3 L`). Depois de uma volta completa estável, muda para o modo com paradas: `X = LapAtual + 30`, F1 em AZUL, sem `PIT`. Na P2: `PARADAS 1 (0.1)`, `PRÓX: 10 L` (`7,08 + 2,37 = 9,45`).

**V31-6 · Chip BOX:** `Lr_stint = 3,5` neutro; `3,0` âmbar; `1,0` vermelho `BOX esta volta`.

**V31-7 · `X` automático cai:** com `X = 140` e o consumo subindo até `ALVO < lim` por 1,5 s → `X` passa para o maior factível e a pílula `BOX ↓` aparece por uma volta. A F1 nunca mostra `PIT` no modo com paradas.

**V31-8 · Página automática:** `OnPitRoad` liga → P2; desliga → P1; caution → P2; verde → P1. Troca manual no meio fica até o próximo gatilho. Com os toggles de CFG-V31-02 desligados, nada troca sozinho.

**V31-9 · Comandos:** `CommandRouter` com teclado e com um botão simulado produz os mesmos efeitos. O leitor de botões (Windows) não aloca no loop e não toma posse exclusiva do dispositivo.

**V31-10 · Desempenho:** PERF-03 estendida a 10.000 chamadas de `StintPlanner` + `RaceOutlook` + `RaceViewBuilder`. PERF-06 mantida com as duas páginas.

**V31-11 · Migração:** `settings.json` v2 → v3 preserva tudo. Perfis antigos sem `pitEntryPct` e `pitLossSec` carregam sem erro.

**V31-12 · Preview:** `FuelPace.Preview` gera `p1-stint-azul.svg`, `p1-stint-vermelho.svg` e `p2-prova.svg` com os dados de V31-2 e V31-3 (e, desde a integração, `p1-stint-box-vermelho.svg`: `Lr_stint = 1,0`, chip vermelho `BOX esta volta`).

**V31-13 · Manual no Windows:** numa prova com pelo menos 2 paradas: (a) ler `BOX em` e o chip a cada volta sem segundo olhar; (b) usar `+1 v` por botão do volante pelo menos uma vez; (c) conferir na P2, no box, se `PARADAS` e `PRÓX` batem com o que foi abastecido.

## 13. Execução

Mesmas regras de autonomia da §11 da v3 (TDD, posse de arquivos, decisões em `docs/v3.1/decisoes.md`, bloqueios em `docs/v3.1/bloqueios.md`, parar só se for preciso alterar fórmula do engine ou apagar dados do usuário). Na execução de 2026-11-29 o Allan autorizou perguntas pontuais; decisões simples são tomadas e registradas sem perguntar.

| Onda | Agente | Entrega | Critérios |
|---|---|---|---|
| 0 | Contratos | branch `feat/v3.1-paradas`; `RaceView`, campos novos do `GlanceView`, esqueletos de `StintPlanner`, `RaceOutlook`, `CommandRouter`; settings v3 com padrões; este PRD em `docs/PRD-v3.1-paradas.md` | build verde |
| 1 | A · Estratégia | `StintPlanner` + `RaceOutlook` | V31-2 (X e ALVO), V31-3, V31-4, V31-5, V31-7, V31-10 |
| 1 | B · Display + Preview | decimais, complemento `+1 v`, chip, pílulas, `RaceViewBuilder`, layout P2, SVGs | V31-1, V31-2 (texto), V31-6, V31-12 |
| 1 | C · Input + Renderer | `CommandRouter`, `WheelButtonReader`, troca de página, desenho da P2 | V31-8, V31-9 |
| 1 | D · Config + Settings | CFG-V31-01 a 06, migração, campos novos do perfil, tela "aprender botão" | V31-11 |
| 2 | Integração | merge, suíte completa, bench (sem regressão > 10% sobre a v3), preview, README e changelog | suíte verde |
| 3 | Revisor (contexto limpo) + correção | `docs/v3.1/revisao.md`, até 2 ciclos | — |
