# Decisões da frente D (Task 4: configurações v3 e Settings)

Formato: contexto → escolha → motivo.

- Migração v2 → v3: o brief pede o arquivo antigo em `.bak`, mas a v3 não fazia cópia → `SettingsStore.Load` copia `settings.json` para `settings.json.bak` (sobrescrevendo) antes de gravar a versão nova, em qualquer migração (v1 ou v2) → o piloto pode voltar atrás; a cópia está dentro do mesmo `try` da gravação, então falha de E/S não impede carregar.
- Limites do chip BOX: faixa 0,5–10 e âmbar > vermelho → se o âmbar não for maior que o vermelho, o vermelho fica e o âmbar sobe 0,5 (no teto, o vermelho desce para 9,5) → mantém o valor que o piloto mais provavelmente quer ver e a normalização é idempotente. NaN cai em 3/1.
- Margem do splash 0–5 (NaN → 1); tanque manual 1–500 (NaN → 100); enums inválidos → padrão (Auto).
- `WheelButtons`: um por comando (vale o último da lista, o aprendido por último); descarta comando `None` ou indefinido, dispositivo `Guid.Empty` e botão negativo → um vínculo assim nunca poderia disparar.
- `Hotkey.TryParse` aceita `Left`, `Up`, `Right`, `Down` (VK 0x25–0x28, sem diferenciar maiúsculas); `ToString` imprime o nome → os atalhos padrão `Ctrl+Shift+Up/Down` precisam registrar. `Ctrl+Shift+P` e `Ctrl+Shift+0` já eram aceitos.
- Número do botão mostrado no Settings: índice + 1 ("Botão 4" = índice 3) → é a numeração do painel de controles de jogo do Windows e do iRacing; o `settings.json` guarda o índice DirectInput (base 0). Mostra também os 8 primeiros hex do GUID, já que o IPC não traz o nome do dispositivo.
- Mesmo botão físico em dois comandos → o aprendido agora ganha e o vínculo do outro comando é removido, com nota na linha ("Este botão estava em «…» e foi movido para cá.") → o `CommandRouter` mapeia um botão para um comando.
- Páginas novas ("Provas com paradas", "Botões") não reaproveitam o `OverlayViewModel` (o `UpdateSettings` leva o `AppSettings` inteiro): uma base `SettingsSectionViewModel` repete a regra dele (debounce de 300 ms, construir sobre o último confirmado, eco x mudança de fora, nova tentativa em "configurações ainda não puderam ser lidas"), sem a re-aplicação de edição feita offline → o que o piloto escreve sem Agent é descartado quando o snapshot chega (o Overlay guarda).
- Validação de atalhos da página "Botões": compara os quatro entre si e com os três confirmados da página Overlay; a página Overlay não conhece os quatro novos (não é desta frente) → um duplicado entre as páginas só é barrado pelo lado novo.
- Estado "aprender botão": só um comando espera por vez (o Agent escuta um); apertar "aprender" em outra linha encerra a espera da anterior; desconexão encerra a espera; resposta que ninguém pediu é ignorada.
