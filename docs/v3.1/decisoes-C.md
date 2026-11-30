# PRD v3.1: decisões da frente C (comandos, página, volante)

Formato: contexto → escolha → motivo.

- Gatilhos automáticos da página → bordas (entrou/saiu do pit road, caution começou/verde), registradas mesmo com a regra desligada; ligar a regra depois não é uma borda → "a troca manual vale até o próximo gatilho" (§7.1) só faz sentido com bordas; ligar um toggle não deve trocar a página sozinho.
- Saída do pit road com caution ainda ativa → P1 (regra literal "sair do pit road → P1"); pit e caution mudando no mesmo quadro → a borda do pit é aplicada antes, então um início de caution nesse quadro vence → é o texto do PRD; anotado em `perguntas.md`.
- P2 escolhida com o carro fora da pista (garagem, espectador, replay, sem sim: estado INATIVO fora do pit road) → desenha a P1 inativa → DP4: "fora do carro: tudo INATIVO, como hoje"; a `RaceView` não tem estado inativo para esmaecer.
- P2 no pit road (INATIVO com o piloto no carro) → desenhada pelo `RaceLayout` com as opções do usuário, sem esmaecer, e o auto-hide não a esconde (o tempo inativo conta como zero só para a P2) → DP4 confirmado pelo Allan; a P1 no pit road continua esmaecida e some após 3 s, como na v3.
- Modo de edição com a P2 escolhida → mostra a P1 → o cromo de edição (alças, texto "arraste…") e o `ScaleFromUserResize` pertencem ao `GlanceLayout`; posicionar a P1 posiciona as duas.
- Posicionamento com a P2 na tela → `OverlayPlacement.Resolve` recebe o tamanho medido da página na tela (o `RaceLayout` também mede) → a janela tem o tamanho da lista desenhada; com o esqueleto do `RaceLayout` (lista vazia) o tamanho é 0 até a frente B.
- A `RaceView` desenhada → reconstruída no thread de UI a partir de `Overlay.Read()` com `RaceViewBuilder.Build`, como a `GlanceView` → nota da frente; cobre o estado sem sim e é o mesmo builder sem alocação.
- `OnPitRoad`/`Caution` mudam sem mudar nenhuma view (o dirty flag não andaria) → o thread de telemetria compara os dois bits uma vez por publicação (`PublishCount`) e pede um render (`InvalidateOptions`) quando mudam → sem isso uma caution que não muda a P1 nem a P2 não trocaria a página; `OverlayStatePublisher` e `RenderScheduler` não são desta frente.
- Comandos do volante → postados no thread de UI e executados pelo mesmo `Execute` dos atalhos → V31-9: mesmo efeito por construção; a página é estado da UI (DP5).
- `CommandRouter` → dicionário reverso `WheelBinding → comando`, imutável; o host troca a instância (campo `volatile`) quando `WheelButtons` muda → o thread do volante lê sem trava e sem alocar.
- Ligação para `None` ou valor fora do enum (255 de um arquivo editado) → ignorada pelo router; duas ligações para o mesmo comando → vale a primeira da lista (`TryAdd`) → defensivo até a frente D garantir uma por comando.
- `LearnButton` → exatamente uma resposta: `ButtonLearned(comando, guid, índice 0-based)` com o próximo botão, ou `ButtonLearnTimeout` após 10 s (relógio do host); um pedido novo substitui o pendente em silêncio (o substituído não recebe resposta) → regra do controlador a partir da UI da frente D.
- Botão apertado durante o "aprender" → é a resposta, não executa o comando ligado a ele → o piloto está configurando; um ±1 acidental mudaria o `X`.
- O Agent não grava a ligação aprendida → a janela Settings grava com o próximo `UpdateSettings` → DP6 só pede a resposta; um dono só para o `settings.json`.
- Leitor do volante sempre ligado (mesmo sem ligações) → o "aprender" precisa dele; o custo é um `Poll` + leitura de estado por dispositivo por passo.
- `IWheelButtons` no `AgentHost` → parâmetro opcional novo no fim do construtor (null = sem volante) → os chamadores existentes compilam; o host liga no `Start` e desliga no `Dispose`; uma falha ao iniciar é logada e o resto segue (Review Focus 5).
- `Vortice.DirectInput` → 3.8.3 existe no nuget.org → mesma versão dos outros pacotes Vortice (DP6).
- Dispositivos lidos → `DeviceClass.GameControl`, `AttachedOnly` (volantes, pedais, button boxes) → teclados e mouses não são botões do volante.
- Janela do `SetCooperativeLevel` → a janela de mensagens do Agent (oculta, de nível superior, do processo) → `Background | NonExclusive` pede uma janela de nível superior do processo; ela existe antes do host.
- Leitura → `Poll()` (sem exceção), `Acquire()` de novo se falhar, `GetCurrentJoystickState(ref JoystickState)` reaproveitando o mesmo objeto → o IL do Vortice 3.8.3 não aloca nesse caminho (conferido por reflexão); uma falha (exceção) só acontece com o dispositivo perdido.
- Redescoberta → lista os dispositivos a cada 300 passos (~5 s) e abre os que não estão abertos; um dispositivo perdido é descartado na leitura que falha e reaberto na varredura seguinte → cobre "desconectou e voltou" sem `WM_DEVICECHANGE`; a enumeração do DirectInput aloca a lista dela nessa varredura (rara), o resto do laço não aloca.
- Primeira leitura de um dispositivo aberto → só linha de base, sem eventos → um botão já segurado ao abrir (ou ao reconectar) não vira um aperto fantasma.
- Ritmo → prazo fixo de 1/60 s com `ManualResetEventSlim.Wait(ms)`; atrasado, não acumula rajada → "no máximo 60 Hz"; com a resolução padrão do timer do Windows (15,6 ms) fica perto de 32 Hz, ainda bem abaixo da duração de um aperto de polegar.
- Testes de comportamento do host → em `tests/FuelPace.App.Tests/Host/AgentHostCommandTests.cs` (classe própria, mesmo `HostRig`) → o `AgentHostTests.cs` já tem ~950 linhas.
- Atalhos dos comandos que não fazem parse → falha como qualquer outra (aviso na bandeja, `HotkeyFailures`), exceto um texto padrão que o parser deste build não lê (as setas antes da frente D) → regra do controlador; a exceção só existe para a suíte desta frente ficar verde sem o parser da D e nunca é tomada depois do merge (o `Normalize` só deixa textos que fazem parse).
