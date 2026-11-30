# PRD v3.1: perguntas

Questões de produto que mudam o que o piloto vê e que o PRD não decide. Cada uma segue com a opção mais conservadora até
a resposta.

## Frente A

- **[Respondida pelo Allan na rodada 1: limitar `Lr_stint` à bandeirada, o X fica.]** **Último stint, antes de voltar ao modo corrida:** depois da última parada a bandeirada fica factível, mas o modo corrida só volta depois de uma volta inteira (§4.1). Nessa volta o X automático pode cair depois da bandeirada (`box em` maior que `faltam`). Hoje: segue o PRD (uma volta de histerese, X sem limite pela bandeirada); o alvo fica mais folgado do que precisa nessa volta. Alternativa: limitar `Lr_stint` ao `Lr` até a bandeirada (exige `LapsToFlag` no `PlannerInput`, mudança de contrato).
- **Volta de saída depois de reabastecer:** o PRD fixa o X no primeiro cruzamento da linha; na volta de saída antes dele o X segue o automático provisório (decisão A). Se o box fica depois da linha, essa volta de saída é quase uma volta inteira. Confirmar em pista.
