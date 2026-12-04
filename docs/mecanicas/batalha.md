# Batalha (PvE)

Dados: 67 batalhas v322 em `captures.db` (sessões 53, 54, 56 e 58; 362 golpes, 5.888 `0x6B`). Código em `Game/Battle/` e `Network/Packets/Map/BattlePackets.cs`. Bloco de status em [status de digimon](../protocolo/structs/status-digimon.md).

## ✅ Fluxo
1. **Abertura:**
   - C2S `0x61` (u32 1, serial do grupo);
   - S2C `0x62` (serial da batalha, `01 02 00 00`);
   - C2S `0x62` (eco);
   - S2C `0x63` (10 blocos: time B, depois A);
   - C2S `0x69` (serial da batalha);
   - S2C `0x10` do tamer com estado 11;
   - S2C `0x69` vazio.
2. **Barras:** a cada **200 ms** o servidor manda um `0x6B` (serial, i32 barra, i32 0) para cada combatente vivo com barra `< 500`. A barra cheia vale **500** (`0x6B` 500 enviado uma única vez). Tempos em [barra de ação](#barra-de-ação-por-passo-de-200-ms).
3. **Escolha (jogador):**
   - O cliente manda C2S `0x35` (50 B): u8 2, u16 ícone (`0x0A` ataque, `0x04` fuga), u8 0, quem age, alvo.
   - O servidor responde com S2C `0x35` (36 B), com o mesmo ícone e o mesmo alvo:
     - **1** = marcada;
     - **4** = desmarcada (vem quando se clica de novo na mesma ação).
   - O cliente pode mandar a escolha durante a animação.
4. **Ação do jogador** (barra cheia e escolha marcada):
   1. `0x35` 3, com ícone e alvo zerados;
   2. `0x68`;
   3. se derrubou: `0x6E` e, se subiu de nível, `0x70`;
   4. `0x67` com lado 2.
   - A escolha é consumida, e o cliente marca de novo.
5. **Ação do selvagem:** age sozinho quando a barra enche: `0x68`, depois `0x67` com lado 1. O alvo é sorteado entre os vivos do time A (só há uma amostra com mais de um).
6. **Animação:**
   - Não há `0x6B` até o cliente mandar `0x69` (~3 s). O servidor responde com `0x69`, e as barras voltam, com a de quem agiu em 0.
   - Se o alvo escolhido morreu, o servidor desmarca: `0x35` 4, com ícone e alvo zerados.
7. **Vitória** (o último inimigo cai):
   - `0x68`, `0x6E`, [`0x70`], `0x67`;
   - logo depois, `0xB1` (EXP do tamer), `0x10` (estado 1), `0x84` (bloco do digimon) e `0x6D` 1.
8. **Derrota por nocaute** (✅ sessão 64, `conn=408`):
   - Quando um digimon do jogador é nocauteado, perde **1 % de `ExpToNext(L)`** via `0x6E` negativo (`EXP = −⌊ExpToNext/100⌋`, `bits = 0`) antes do `0x67`.
   - Ao cair o último digimon do jogador: `0xB1`, `0x10` (estado 1), `[0x4F se ganhou título]`, `0x84` (**com `HP = 0`**) e `0x6D` **2** (um por digimon), **sem teleporte (`0xB0`)**.
   - Na volta ao mapa (`S2C 0xB4`), **apenas o líder** revive (`HP = 10` em `conn=408`) e volta a regenerar via `0xB2` (`15 → 20 → ...`); os demais digimons nocauteados permanecem com `HP = 0` e **não** regeneram automaticamente.
9. **Fuga:**
   - `0x35` 3;
   - `0x65` (serial do digimon), `0x6A` (serial do tamer);
   - `0x6D` **2**. Conta como derrota: o jogo dá o título "First Lose".
10. **Saída da tela de resultado:** 6,6 s depois do `0x6D`, o cliente manda C2S `0xB4` com o bloco de cada digimon, e o servidor devolve cada um.

## ✅ `0x67` (1372 bytes)
- Posições 0..4 são o time de quem age e 5..9 o outro time, com 136 bytes por posição.
- O fim do pacote: u32 lado (1 inimigo, 2 jogador), u32 id da skill (0 = ataque básico), 3 bytes de Card Slash por slot (1 = ativou) e 1 byte da fonte de dano. Layout completo do lado do cliente em [cliente](../cliente/batalha.md#-layout-do-0x67).

| Off | Tipo | Campo |
|---|---|---|
| 0 | 16 B | serial |
| 16 | i32 ×3 | HP, VP, EVP depois do golpe |
| 28 | i32 | barra de ação |
| 36 | u8 | quem age: **1** ataque básico/skill corpo-a-corpo (`Type = 1`), **2** skill à distância (`Type = 2`, `DigimonRPG.bin @ 0x00AF552B`) |
| 37 | u8 | alvo: **1 acertou, 3 errou** (dano 0), 4 crítico, 5 combo; em skills multi-alvo, preenchido independentemente para cada alvo vivo atingido |
| 64, 68 | u32 | Characteristics de ataque que ativaram (ator; `attribute_us`) |
| 72, 76 | u32 | Characteristics de defesa que ativaram (alvo) |
| 80..95 | u32 ×4 | Characteristics exclusivas (EC) que ativaram (✅ capturas: EC 300 em 12 de 12 usos da skill 1078) |
| 96 | u32 | Characteristic adicionada (`add_attribute_us`, ids ×10 000) |
| 134 | u16 | ações feitas na batalha |

## ✅ Dano do ataque básico
**dano = ⌊ATK² / (10·DEF) · mult⌋**, com o ATK de quem ataca e o DEF de quem apanha, como estão no `0x63`, multiplicado pelo fator de afinidade e atributo `mult`.
- O `0x70` atualiza o ATK no meio da batalha: Mondrake L1 → L3 com 145 / 163 / 180 de ATK dá 33 / 42 / 51 de dano contra DEF 63.
- **Ataques neutros:** O dano é exato nos pares sem vantagem/desvantagem (ex: Hopmon neutro contra Yuramon): $mult = 1{,}0$.
- **Vantagem de afinidade e atributo:**
  - Triângulo clássico (byte 161 do bloco): Vacina (1) > Vírus (3) > Dados (2) > Vacina (1). Vantagem dá $\times 1{,}05$, desvantagem dá $\times 0{,}90\dots 0{,}95$.
  - Afinidade elemental (coluna 22 de `digimon_us`, bitmask no byte 162): Fogo (1) > Natureza (2, 9) > Água/Gelo (8, 10) > Fogo (1). Vantagem dá $\times 1{,}05$ (ex: Gigimon fogo vs Yuramon planta dá dano $+5\%$, explicando os 2~5 pontos a mais).
- Skills: o id vem no fim do `0x67` (236 ×1,08, 144/145 ×1,15 e ×2, 701/702 dos inimigos, 1078 multi-alvo). Multiplicador de skill acumula com a afinidade.

## ❓ Acerto e Esquiva *(precisa de revisão)*
- Análise de **661 golpes limpos** (sem Card Slash) em `captures.db` (167 batalhas, sessões 13–64) mostra forte dependência da razão **`BR_atacante / BR_defensor`** ($2\Delta\text{LL} = 65{,}0$, $p < 10^{-14}$ contra taxa fixa):
  - `BR_a / BR_d ≥ 2,50`: **0 erros em 120 golpes (0,0 %)** — maior razão que já errou foi `2,407` (`BR 1377 → 572`).
  - `BR_a / BR_d ≈ 2,00`: **8,0 %** de erro (9/112).
  - `BR_a / BR_d ≈ 1,00`: **21,5 %** de erro (14/65).
  - `BR_a / BR_d < 0,80`: **26,3 %** de erro (35/133).
  - Controlando por `BR_a / BR_d`, lado (`P→W` vs `W→P`), tipo de golpe (básico vs skill), diferença de nível e atributo não apresentam efeito residual significativo.
- **Fórmula provisória no emulador:** $\text{HitChance} = \operatorname{clamp}(0{,}66 + 0{,}13 \cdot \text{BR}_a / \text{BR}_d,\; 0{,}05,\; 1{,}00)$, aplicando os bônus de `BR` dos cards de ataque/defesa (`BrBonusPercent`).
- ✅ **Cards de acerto garantido (*100% Hit*):** `Golden Drill X` (card `74`) teve **77/77 acertos (0 % erro)** nas capturas; cards da família *Golden Drill* e *Fenrir Sword* usam `GuaranteedHit = true`.
- ⚠️ **Revisão pendente:** a menor razão capturada foi `BR_a / BR_d ≈ 0,35`. Faltam capturas com `BR_a ≪ BR_d` (ex.: Digimon nível baixo atacando alvo de BR muito superior) para confirmar o piso real da curva e se há mudança de inclinação em extremos.

## Barra de ação (por passo de 200 ms)
- ✅ **Jogador (fórmula exata do cliente, `DigimonRPG.bin @ 0x0085E0B8`):**
  - Início da barra no oficial, extrapolado do 1º `0x6B` (`tools/proxy/captures.db`, 199 batalhas): na abertura o `S2C 0x69` sai **~330 ms** depois do `C2S 0x69` (mediana 327 ms) e a barra do jogador começa **~520 ms** depois dele (mediana 522 ms); a dos selvagens ~80 ms depois. Na retomada, todas voltam **~190 ms** depois do `S2C 0x69` (mediana 190 ms em 1160 amostras).
  - O oficial enche em contínuo e amostra a cada 200 ms: o 1º `0x6B` tem valor parcial (ex.: 103 com step 19, 1 logo depois da retomada) e os seguintes somam `6·step`.
  - Depois disso, anima localmente a cada `30 ms` somando o inteiro `step = ⌊min(50, (4 − 2,5/L)·4 + AGI/25)⌋`. Como descarta o resto de `timeGetTime()`, a 60 FPS cada passo leva **~33,3 ms** (`6` passos a cada `200 ms`).
  - No emulador, a barra enche em contínuo (`6 × step` por 200 ms) a partir de `OpeningDelay = 850 ms` (jogador) / `WildOpeningDelay = 410 ms` (selvagens), contados do `C2S 0x69`, ou de `ResumeDelay = 190 ms`, e é amostrada a cada 200 ms. O cliente só conta depois da corrida de entrada (~600 ms), então o servidor nunca enche antes da barra visual. O `S2C 0x69` da abertura sai `OpeningReply = 330 ms` depois do `C2S 0x69`, como o oficial (o cliente só destrava as barras ao recebê-lo).
  - Haste: a barra do ator zera e as barras do jogador seguem enchendo durante a animação até a próxima ação (o cliente faz o mesmo com `+0xd24`, ver [cliente](../cliente/batalha.md#-sincronia-das-barras-cliente--servidor)).
  - O campo `off296` do bloco de status usa a versão contínua `⌊min(50, (4 − 2,5/L)·4 + AGI/25) · (200/30)⌋` (**26/26 amostras de L1 a L160 com 0 erros**): L1 (AGI 10) → 42, L2 (AGI 12) → 76, L3 (AGI 14) → 88, L10 (AGI 32) → 108, L11 (AGI 60) → 116, L20 (AGI 76) → 123, L160 (AGI 95) → 131.
  - Ao atingir `500`, o servidor envia `0x6B(..., 500)` **uma única vez** e para de enviar para aquele combatente até a ação ocorrer.
- ✅ **Selvagem:**
  - Pelo BR: ⌊15,98·BR^0,2 − 30,29⌋. Valores: BR 85 → 8, 165 → 14, 1040 → 33. Ficam 13 de 16 exatas e 2 a ±1.
  - ❓ O Yuramon L2 com BR 65 enche 8.

## ✅ Selvagens no mapa
- **Grupo comum:** a batalha é instanciada. O grupo **segue andando** (estado 1/4, nunca 11) durante e depois da batalha, e o mesmo serial é enfrentado várias vezes (`b1268476`, 6 vezes). Os inimigos voltam com HP cheio. O emulador cria cópias novas dos membros a cada batalha.
- **Grupo exclusivo:** fica em 11 durante a batalha e morre na vitória (8, depois 12). É o caso dos Otamamon da sessão 56 (byte 44 do `0x11` = 3) e do `V-mon(Tamed)`. No emulador é `Exclusive="true"` no `<Spawn>`.

## ✅ Tamer
- O offset 42 do `0x10` guarda o estado, com os mesmos códigos do `0x11`: 1 parado, 5 andando, 11 em batalha. O offset 43 é a direção.
- `0xB1` (1252 B): u16 ?, u16 nível, u32 0, i32 EXP, i32 EXP para o próximo (5·(L + 1)). Ver [EXP](formulas-exp.md).

## ✅ Recuperação
- Nenhum `0xB2` durante as batalhas.
- No fim, o oficial cura **logo**: 0,04–0,34 s depois do `0x6D` (41 de 41 batalhas sem HP/VP cheio), ainda na tela de resultado. Depois o tick de 5,2 s segue a partir daí. Ver [tick do mapa](tick-mapa.md).
- O emulador para a recuperação na batalha e agenda a próxima para 0,2 s depois do fim.

## ✅ Skills, invocação e recompensas (sessão 56)
- Skill (`digimon_skill_us.dat`): ícones `0x0B`/`0x0C` no `0x35`, só aprendida e com VP para o custo (`20 + nível exigido`); o id vai no fim do `0x67`.
  - **Coluna 4 (`Type`):** `1` corpo-a-corpo (offset 36 = `1`), `2` à distância (offset 36 = `2`, ex.: `701` *Lullaby Bubble*, `1078` *Sun of Sorrows*).
  - **Coluna 5 (`TargetCount`):** `1` alvo único (695 skills), `2` dois alvos (13 skills, ex.: `9` *Double Fire*), `5` área / todos os inimigos vivos (353 skills, ex.: `1078` *Sun of Sorrows*). Em skills multi-alvo, cada alvo vivo rola acerto/dano independentemente e cada inimigo derrubado gera seu próprio `0x6E` antes do `0x67`; inimigos já nocauteados ficam com `offset 37 = 0`.
  - **Selvagens:** ✅ o grau do grupo decide (153 ações capturadas). Sempre o ataque básico sem skill aprendida (nível 0 no bloco do `0x63`, ex.: espécie 54 só com `90` nível 0); Veteran com skill aprendida e VP usa skill em toda ação (79 de 79: Dracumon `631`/`632`, espécie 641 `701`/`702`); Beginner quase nunca (2 de 26, ❓ `WildBeginnerSkillChance` 8 %). Com as duas, a 1ª saiu em 50 de 78 (❓ `WildFirstSkillShare` 2/3). O alvo segue sorteado (só 3 amostras com mais de um candidato).
  - ❓ Multiplicador ajustado `1 + 0,0075·(nível exigido + 4) + 0,01·(nível − 1)` em 4 medidas.
- Captura comum: `0x35` ícone 1 (alvo = selvagem) → `0x68` → `0xB3` → `0x35` 3, até 3 por batalha. Ver [captura](captura.md).
- ✅ Itens: o v322 não usa item em batalha. O inventário recusa com o texto `0xabd`, o `0x35` não tem ícone de item e nenhum `0x41` aparece nas 167 batalhas capturadas. O servidor responde `0xC3` a um `0x41` em batalha. Ver [cliente](../cliente/batalha.md#-itens-em-batalha-não-existem-no-v322).
- Invocação: `0x35` ícone 2 (alvo = serial do digimon do time) → `0x35` 1; com a barra cheia `0x68` → `0x64` (720: `u8 2`, `u8 posição`, `u16 0`, `u32 0`, bloco, 16 zeros) → `0x35` 3. Entra com a barra zerada.
- Inimigo derrubado: cada digimon do jogador que está de pé ganha a **EXP inteira** (um `0x6E` por digimon, quem derrubou primeiro); os **bits vêm uma vez**, no `0x6E` de quem derrubou.
- Fim com vários: `0xB1`, `0x84` e `0x6D` um por digimon; o `0xB4` de cada um na saída do resultado.

## ✅ Card Slash (`0xA0` / `0xA1` / `0x67`, sessões 64+)
- Os cards precisam estar equipados em um dos **6 Card Slots** do inventário (`0x02` offsets `784..1239`, movidos via `0x90`).
- Em batalha, o jogador equipa até **3 cards** (`slot = 0, 1, 2`) via **`C2S 0xA0`** (98 B: `u32 slot` + `76 B CardRecord` + `18 zeros`) e desequipa via **`C2S 0xA1`** (98 B), ambos sem resposta S2C.
- **Limite de 20 Card Slash por batalha:** ✅ cada card ativado gasta 1 (o cliente desconta por card, `0x00af4f60` linhas 1095-1164; ao chegar a 0 desequipa os 3 slots). Greed (EC `0x34`/`0x3b`/`0x70`) devolve os da ação.
- **Momento de ativação (`card_info_us.dat` col. 23):**
  - `1` (**Ataque**): ativa no turno de ataque do jogador (`side = 2`), gravando `+40/+44/+48` (`CardId` dos slots `0..2`) e `+52/+56/+60` (quantidade restante após consumir 1) na entrada do **atacante** (`0x67`, `s0..s4`).
  - `2` (**Defesa**, `conn=446`): ativa quando o inimigo ataca (`side = 1`), gravando nos mesmos offsets `+40..63` na entrada do **defensor** (`0x67`, `s5..s9`), mesmo se o golpe inimigo errar.
- **Sincronização:** o cliente toca a animação do Card Slash (+0,5–1,0 s) antes de enviar `C2S 0x69`, logo o servidor não precisa de delay artificial extra.
- **Efeitos (`Resources/Card/CardEffects.xml`, tipos em `Game/Battle/Cards/CardEffectTypes.cs`, ver [dados](../emulador/dados.md#efeitos-pr-41-e3-e4)):** cobre os cards padrão de PvE/loja (`+X%` dano, recuperação de HP/VP/EVP individual e em grupo, AoE 100%, mudança de atributo, sacrifício, roubo de vida, `Slot Return`, `Haste`, `+X%` DEF, `−X%` dano recebido e reflexão `Reverse Sevens`).
- **Revisão do `CardEffects.xml` (2026-12-03):**
  - **Fonte:** o binário não tem valor de efeito de card. A `card_info` só traz o texto (colunas 4..10 e 25), o gatilho (coluna 23) e a coluna 29 (0 = card de monstro). Então a revisão foi contra o texto e as capturas.
  - **Capturas:** só 3 cards aparecem nelas, e as amostras batem com o XML:
    - Golden Drill X (74): 29 usos, acertou todos os alvos vivos, nenhum MISS;
    - Recovery Floppy L (19): +50 HP nas 2 amostras;
    - Defense Plug-In C (5): a única amostra é MISS, então não mede nada.
  - **Corrigido:** Data Explosion (136) passa de +110 % para +100 %, que é o da descrição. A coluna 25 dele repete a do Data Explosion_V2 (31, +110 %).
  - **Adicionados, todos de ataque:**
    - Chaotic Wave (35): o alvo perde 2000 de EVP ao ser atingido (`TargetEvpLoss`);
    - Emotion Explosion (133, card de GM): derruba o alvo (`InstantKill`);
    - Super Power Charger (722): acerto garantido e +100 %;
    - os 31 selos (5000..5030): +5 %.
  - ❓ **Sem efeito por falta de regra ou de sistema:**
    - Data Copy (14): atacar com o ATK do oponente; só Battle Zone;
    - Evolution Cancel (32): desevoluir o alvo; falta saber o pacote que avisa o cliente;
    - Bandaid of Love (36) e No Items Allowed (40): não há sistema de bloqueio de cards;
    - Royal Knights Force (75/76/130), Avalon's Gate (85/131), Emperor's Fang (86/132), Magnum Kick (123), Urgent Fear (127): golpe de outra espécie, com dano desconhecido;
    - Red/Green Energy (300/301): evento do Xuanwumon;
    - Haste (for Ladder) (10001): marcado como indisponível.
  - **Outras divergências:**
    - Death-X Evolution (114) é card de monstro e diz 80 % na descrição e 60 % na coluna 25 (o XML usa 60);
    - CSAT Mirror (80) diz "Defense-only" mas tem gatilho 1 (ataque); o XML segue o gatilho.

## Characteristics (`Game/Battle/Characteristics.cs`)
- ✅ Cada espécie tem até 8 Characteristics nas colunas 13..20 do `digimon_us` (ids de `attribute_us`; o Huanglongmon tem 30 *Recovery*, como diz a `resonance_us`).
- ✅ `attribute_us`: coluna 2 tipo (1 ataque, 2 defesa), 3 alcance (1 corpo a corpo, 2 distância, 0 todos), 4 alvos (1 único, 5 vários, 0 todos); o texto dá o efeito: dano +10/15/20/25 %, defesa +10/15/20 %, crítico, esquiva 100 %, combo (Double Attack), Recovery (15 % HP/VP), Aiming/Detailed (anulam as de defesa), Amplification (crítico/combo mais forte), Tenderness (crítico/combo recebido mais fraco).
- No emulador, as de ataque sorteiam por ação e as de defesa por alvo, quando o golpe combina (alcance pela skill, vários alvos pela lista); no máximo 2 por lado vão no `0x67`.
- ❓ A chance de ativação ("com certa probabilidade") e os multiplicadores de crítico/combo não estão nos dados: `GameOptions.CharacteristicChance` (10 %), `CriticalMultiplier` (1,5), `ComboMultiplier` (2), `AmplificationBonus` e `TendernessReduction` (25 %). As capturas têm 12 ativações de um único digimon (Madness 5×, Amplification 2×), sem CRIT.
- ❓ Characteristics adicionadas a um digimon (NPC da Time Village, ressonância, itens, D-ark "+5 % de chance") e os EC não têm fonte de dados: o emulador não sorteia EC nem add_attribute.

## Golpe no emulador (`Game/Battle/Battle.cs`)
`Battle.Attack` roda as etapas nesta ordem (a ordem dos sorteios no `Random` faz parte do comportamento):
1. `ChooseSkill`: skill do slot se aprendida e o VP paga; senão ataque básico.
2. `ResolveModifiers` → `AttackPlan`: cards de ataque e os efeitos que valem antes do golpe (custo de HP, cura, evolução), alvos (AoE pelo card ou pela skill), cards de defesa e bônus de dano do equipamento.
3. `Strike` por alvo: Characteristics (`ApplyCharacteristics`: as de defesa do alvo, esquiva, dano/defesa a mais, crítico/combo), fórmula, `CardBonusDamage` (dano por HP atual, Digimon Graveyard com `HalveEnemyHpProbability` ❓ 20 %), reflexão, `LeaveOneHp`, dano e `AfterHit` (roubo de vida, cura por acerto do equipamento).
4. `GaugeAfterAttack`, `GrantKnockoutRewards` (`0x6E` antes do `0x67`) e o `0x67`; depois vitória, derrota ou animação.

## ❓ Em aberto
- Fator de atributo no dano, itens em batalha, precisão do multiplicador de skill.
- Chance de acerto real e a chance de fuga (as 2 fugas capturadas deram certo).
