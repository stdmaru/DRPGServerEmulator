# Batalha no cliente (v322)

Especificação 1:1 do sistema de batalha no cliente novo (`src/DRPG.Client/Features/Battle/`), baseada no binário `DigimonRPG.bin.orig` (v322) e nas capturas em [batalha PvE](../mecanicas/batalha.md).

## ✅ Ciclo de vida e pacotes

| Etapa | Pacote | Evidência v322 | Comportamento |
|---|---|---|---|
| Engajar selvagem | C2S `0x61` (34 B) | `0x00ae9210` | Clique no selvagem a ≤ 2 células (`FieldActions.PressGround`) |
| Confirmação | S2C `0x62` (20 B) → C2S `0x62` (34 B) | `0x00afaea0` | Salva serial da batalha, tipo (1=PvE, 2=PvP), lado e ecoa `0x62` |
| Criação | S2C `0x63` (6960 B) → C2S `0x69` (46 B) | `0x00afb2a0`, `0x00afc404`, `0x00ae9140` | Popula Team B (0..4) e Team A (0..4), imprime `text[0xdb6]` (`Start Battle`, amarelo), carrega mapa de batalha (`0x00b39340`), fecha janelas do campo (`0x00aba0e0`), inicia BGM (`sound\bgm_bt1.ogg`) e envia `0x69` |
| Barras | S2C `0x6B` (24 B), `0x68` (0 B), `0x69` (0 B) | `0x00afc930`, `0x0085dfd0` | `0x6B` grava apenas `ServerGauge` (`+0x8bc`); barra visual (`+0xac0`) preenche exclusivamente a cada 30 ms (`floor(min(50, (4 − 2.5/L)·4 + AGI/25))`) |
| Escolha | C2S `0x35` (50 B) ↔ S2C `0x35` (36 B) | `0x00ae89b0`, `0x00ae8e40`, `0x00ae9a00`, `0x00aed390` | Ataque (`0x0A`), Skill 1 (`0x0B`), Skill 2 (`0x0C`), Captura (`0x01`), Invocação (`0x02`), Fuga (`0x04`), Evolução (`0x14`..`0x16`) |
| Resultado de ação | S2C `0x67` (1372 B) → C2S `0x69` (46 B) | `0x00af4f60`, `0x007f4080` | Dash corpo-a-corpo (`.ani` 4) → ataque/skill (`.ani` 6/9/10) → impacto (`Hurt` `.ani` 7 / `Dead` `.ani` 8 + `df_normal_num`/`df_normal_text`) → retorno (`.ani` 5) → envia `0x69` ao chegar no slot |
| Captura | S2C `0xB3` (744 B) | `0x00af9a30`, `0x00ae8e40`, `0x00b4e550` | Até 3 tentativas (`CapturesUsed < 3`), cursor `Interface\cursor_capture.spr` (`0xb`) + aviso central `text[0xede]`, erros de validação `0xb2e..0xb32`, sons `be_dgcapt` + `be_captwin`/`be_captlose` (atrasado) e inclusão do capturado na party (`0x00b5a7d0`) |
| Invocação / Evolução | S2C `0x64` (720 B), `0x9E` (8 B), `0x80` (696 B), `0x81` (720 B) | `0x00abf04a`, `0x00af9e30`, `0x00ae9ac0` | Adiciona digimon invocado ao Team A; evolução valida EVP (30/50/60, erro `0xda2`), atalhos rápidos `Shift+Q/A/Z`, atualiza forma evoluída com `effect_evol` e envia `0x69` |
| Card Slash | C2S `0xA0` / `0xA1` (98 B) | `0x00b598c0`, `0x00b59ef0`, `0x009b8ac0`, `0x00b4e550` | 3 slots de batalha + dropdown 6 linhas com ícones `Sprite\nc_001.spr` (`Card_Info_US.dat` col. 11), contador superior esquerdo `GUI\dr2_main_001_013.spr` (limite padrão `20`) e sincronia de pilha no consumo |
| Recompensas e fim | S2C `0x6E` (32 B), `0x70` (696 B), `0xB1` (1252 B), `0x84` (696 B), `0x6D` (1 B) | `0x00ab9df0`, `0x00b4e550`, `0x00a1bc27` | Contador `200 → 280` (`Effect\effect_winmark.spr` + `bt_win.wav` ou `Effect\effect_defeatmark.spr` + `bt_lose.wav`, sem caixa de texto) `→ 398` (6,6 s a 30 Hz); EXP/Bits vão para o chat |
| Volta ao campo | C2S `0xB4` (710 B = 696 + 14) × digimon | `0x00afdd70`, `0x00ada540` | Imprime `text[0xd9e]` (amarelo), envia `0xB4`, restaura mapa/BGM/minimapa e aplica fade de 14 quadros (`100..113`) |

## ✅ Animações `.ani`, barras e efeitos (`0x007f4080`, `0x00a0d340`, `0x00a13e60`, `0x00a11d50`)

- **IDs `.ani` (`0x007f4080`, `0x00ad0160`, `0x00ad0300`, `0x00859340`, `0x0085e4c0`):** `0x11` (17) Idle de batalha (fallback `1`), `4` Walk (esquiva de MISS, `(±8, ±4)` px/step em `0x0085e5b0`), `5` Run (entrada em cena, dash até `(alvo ± 1, alvo ± 1)`, retorno ao slot e fuga, `(±16, ±8)` px/step), `6` Ataque básico, `7` Hurt/Flinch (golpe letal toca `7` inteiro antes de ir para `8`), `8` KO/Dead (**congela no último quadro**), `9` Skill 1, `10` Skill 2.
- **Pacing de golpe (`0x007f55d0`, `0x007f4080`, `0x00859340`):** impacto + som (`be_impact1`/`be_impact2`/`be_attackmiss1`) disparam no quadro `offset == 7`; ao fim do golpe o atacante entra em pausa de recuperação (`BattleIdle` a partir do quadro `6` para ataque ou `3` para skill) antes de correr de volta e enviar `C2S 0x69`. O contador de fim (`200 → 280 → 398`) pausa enquanto o último ataque/reação ainda está em andamento (`0x00b4e550` linhas 270–275) e para a BGM (`0x00b426e0`) no passo `280` antes de tocar `bt_win.wav`/`bt_lose.wav`.
- **Barras sob os combatentes (`0x00a13e60`, `0x00a0fe11`, `0x00a0ff79`):** usam `GUI\dr2_sub_007_014.spr`, passo vertical de `5 px`:
  - **Team A (jogador):** 3 barras (HP quadro 1, VP quadro 2, Gauge local `+0xac0` quadro 3) em `y + 13`, exibidas apenas quando vivo e parado (`Idle`).
  - **Team B (inimigos):** 2 barras (HP quadro 1, `ServerGauge` `+0x8bc` de `S2C 0x6B` quadro 3) em `y + 10`, exibidas **apenas sob o mouse (hover)**. Inimigos nunca enchem gauge client-side.
- **Anel do digimon ativo (`0x00a0d340` linhas 148–175, `0x00a0ee50`):** `Effect\effect_turn.spr` em modo aditivo (`push 1`): quadro `0` parado enquanto `ServerGauge (+0x8bc) < MaxGauge (+0x8e8)`, animado a cada 2 passos quando cheio.
- **Efeitos de batalha (`0x00a1b670`, `0x00a26ab0`, `0x00a45230`, `0x00a47e80`):**
  - Evolução (`0x01`, `0x00a4a865`, `0x00a46e0a`): `Effect\effect_evolution01.spr` em `(x − 150, y − 400)`, 2 passos/quadro, **aditivo (`push 5`)**.
  - Level-Up (`0x22`, `0x00a4b5bc`, `0x00a46e0a`): `Effect\effect_levelup.spr` centralizado em `(x, y)`, 2 passos/quadro, **aditivo**.
  - Impacto de dano (`0x24`, `0x00a4f63e`, `0x00a46e0a`): `Effect\effect_damage_1.spr` centralizado em `(x, y − height + 35)`, 1 passo/quadro, **aditivo**.
  - Captura (`0x7a`/`0x79` → `0x7b`/`0x7c`, `0x00a4b069`..`0x00a4b363`): `Effect\effect_capture_b.spr` (aditivo) + `Effect\effect_capture_a.spr` (opaco) em `(x − 100, y − 300)`, 2 passos/quadro; no quadro `0x15` (passo 42) dispara `Effect\effect_capture_sucess.spr` (`0x7b`, aditivo, `(-125, -200)`) + `"Taming success"` + `be_captwin` (`0x11`) ou `Effect\effect_capture_fail.spr` (`0x7c`, aditivo, `(-125, -200)`) + `"Taming failure"` + `be_captlose` (`0x16`). Ao pedir captura, imprime `text[0xb33]` em branco (`0x00ae90de`).
  - Card Slash (`0x06`/`0x05`, `0x00a1bdaa`, `0x00a452b6` `+0x2cfd`, `0x00af6066`..`0x00af6218`): `Effect\effect_cardslash_blue.spr` (opaco color-key) + `Effect\effect_cardslash_light.spr` (aditivo) em **`UiGroup.Center`** (`400 − w/2, 300 − h/2`), 2 passos/quadro; pausa a animação dos combatentes e o contador de fim até terminar (`0x00afdba0` / `0x00afe1c0` / `0x00b4e550`) e ecoa `text[0xdc5]` (`"'%s' used card %s ."`) em verde-menta `(164, 229, 197)` no chat.
  - Skills (`0x00a3da9c`, `0x00a4d7df`/`0x00a4d82d`, `0x00a46e0a`): `Effect\effect_{spriteId:03d}_sa{1|2}.spr` (aditivo); ranged usa metade dos quadros por direção (`0..N/2-1` em `(x − 200, y − 200)` para SE, `N/2..N-1` em `(x − (w − 200), y − (h − 200))` para NW).
- **Chat oficial de skill (`0x00af7043`):** ao usar skill (`SkillId != 0`), imprime `text[0xdc9]` (`"%s used %s skill."`) em laranja `(255, 165, 0)` usando `Digimon_Skill_US.bin`.
- **Digimons mortos (`0x007e79d0`):** `.ani` 8 congela no último quadro e reduz o alpha progressivamente (`25 − offset · 3`, mínimo `10/32` translúcido); no hover o badge exibe o nome em vermelho (`0xFF`, `0x00a0d340`).
- **Números de dano e MISS (`0x00a11d50`):** sprites `Interface\df_normal_num.spr` (passo `-33 px`, tabela de bounce `[0, -9, -10, -1, 2]`, sobe e faz fade a partir do passo `19`) e `Interface\df_normal_text.spr` (HIT/MISS/CRIT entra nos passos `6..9` e permanece fixo em `(+16, -12)` fazendo apenas fade `0x32 − step` no lugar).
- **Vitória / Derrota (`0x00a1bc37`, `0x00a4ff38`, `0x00a5002b`):** `Effect\effect_winmark.spr` (`0x59`: 2 passos/quadro, segura quadro `8` por 40 ciclos, fade após quadro `12`) ou `Effect\effect_defeatmark.spr` (`0x5a`: 2 passos/quadro, segura quadro `3` por 40 ciclos, opaco até o fim), centralizado em `UiGroup.Center`. Não existe caixa/janela de vitória.

## ✅ Posições dos 10 slots e câmera (`0x00abc1f0`, `0x00afe310`)

- **Câmera:** scroll fixo `(250, 206)` em 800×600. Em widescreen o chão e objetos do mapa usam `FieldMap.Camera` no ponto focal `(650, 506)` preso aos limites do mapa (cobrindo a tela sem repetição de bordas), enquanto os combatentes, barras, efeitos e hit-test usam `BattleView.EntityCamera` centrado no mesmo ponto focal `(650, 506)` (mantendo os dois times centralizados na tela).
- **Entrada:** combatentes nascem em `(slotX ± 4, slotY ± 4)` e caminham até o slot (`0x00ad0160`/`0x00ad0300`).
- **Fuga:** jogador caminha `(+6, +6)`, inimigo `(-5, -5)` (`0x00afaae0`).

| Slot | Team B (Inimigos, Dir 7 / SE) | Team A (Jogador, Dir 3 / NW) |
|---:|---|---|
| 0 | `(7, 12)` | `(12, 18)` |
| 1 | `(5, 14)` | `(14, 16)` |
| 2 | `(9, 10)` | `(10, 20)` |
| 3 | `(7, 10)` | `(12, 20)` |
| 4 | `(5, 12)` | `(14, 18)` |

## ✅ UI de batalha (`BattleHudWindow`, `0x00b67b10`, `0x00b68320`)

- **Grupo `TopRight`:**
  - Fundos `GUI\dr2_main_001_001.spr` quadros 0 `(521, 0)`, 1 `(747, 0)`, 2 `(635, 0)`.
  - Comandos: Captura `(526, 18)` (`C`), Invocação `(562, 18)` (`R`), Evolução `(598, 18)` (`E`).
  - Card Slash: 3 slots 32×32 em `(639, 18)`, `(675, 18)`, `(711, 18)` (`1`/`2`/`3`, dropdown passo `38 px`, `~` desequipa).
  - Ataque/Skills: `(750, 20)` (`F1`), `(750, 53)` (`F2`), `(750, 86)` (`F3`).
  - Subpainel de Evolução (`0x00b65a70`, `0x00b664a0`): fundo `GUI\dr2_main_001_000.spr` quadro 1 em `(553, 55)`, botões `001_010..012` em `(559, 55/90/125)` e retratos `Sprite\icon_%03d.spr` quadro 2 em `(+44, +5)`.
- **Grupo `TopCenter`:**
  - Painel de Invocação (`0x00b68870`, `0x00b68e30`): fundo `GUI\dr2_main_001_009.spr` quadro 0 em `(249, 0)` e 4 slots 64×64 em `(252, 4)`, `(320, 3)`, `(387, 3)`, `(454, 3)` com retratos da party e quadros 1 (ativo) / 2 (indisponível).
- **Grupo `BottomCenter`:**
  - Fuga (`Ctrl+X`): `(744, 477)` com moldura em `(740, 473)`.
  - Barra de TP no `FieldHud` (`0x00b8cc87`..`0x00b8cefe`): moldura `(454, 473)` (quadro 0 + quadro 1 alpha `0x14`), barra `(464, 481)`, selo `(672, 479)` (`dr2_main_000_008.spr`, pisca quadros `0..2` a cada `100 ms` quando 100% cheia, quadro `0` caso contrário).
- **Ícones de ação reservada (`0x00b66f60`):** `GUI\DR2_bt_reserve_01..06.spr` em `(-25, -130)` sobre o alvo/ator.
- **Troca de digimon ativo:** `Tab` (`0x00b498d0` → `0x00afd230`) ou clique no próprio digimon (`0x00b4c1a0`).
