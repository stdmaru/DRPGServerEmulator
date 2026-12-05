# Batalha no cliente (v322)

Especificação 1:1 do sistema de batalha no cliente novo (`src/DRPG.Client/Features/Battle/`), baseada no binário `DigimonRPG.bin.orig` (v322) e nas capturas em [batalha PvE](../mecanicas/batalha.md).

## ✅ Ciclo de vida e pacotes

| Etapa | Pacote | Evidência v322 | Comportamento |
|---|---|---|---|
| Engajar selvagem | C2S `0x61` (34 B) | `0x00ae9210` | Clique no selvagem a ≤ 2 células (`FieldActions.PressGround`) |
| Confirmação | S2C `0x62` (20 B) → C2S `0x62` (34 B) | `0x00afaea0` | Salva serial da batalha, tipo (1=PvE, 2=PvP), lado e ecoa `0x62` |
| Criação | S2C `0x63` (6960 B) → C2S `0x69` (46 B) | `0x00afb2a0`, `0x00afc404`, `0x00ae9140` | Popula Team B (0..4) e Team A (0..4), imprime `text[0xdb6]` (`Start Battle`, amarelo), carrega mapa de batalha (`0x00b39340`), fecha janelas do campo (`0x00aba0e0`), inicia BGM (`sound\bgm_bt1.ogg`) e envia `0x69` |
| Barras | S2C `0x6B` (24 B), `0x68` (0 B), `0x69` (0 B) | `0x00afc930`, `0x0085dfd0` | `0x6B` grava apenas `ServerGauge` (`+0x8bc`); barra visual (`+0xac0`) preenche exclusivamente a cada 30 ms (`floor(min(50, (4 − 2.5/L)·4 + AGI/25))`); sincronia com o servidor em [barras](#-sincronia-das-barras-cliente--servidor) |
| Escolha | C2S `0x35` (50 B) ↔ S2C `0x35` (36 B) | `0x00ae89b0`, `0x00ae8e40`, `0x00ae9a00`, `0x00aed390` | Ataque (`0x0A`), Skill 1 (`0x0B`), Skill 2 (`0x0C`), Captura (`0x01`), Invocação (`0x02`), Fuga (`0x04`), Evolução (`0x14`..`0x16`) |
| Resultado de ação | S2C `0x67` (1372 B; [layout](#-layout-do-0x67)) → C2S `0x69` (46 B) | `0x00af4f60`, `0x007f3df0` | O ator recebe o comando de ataque/skill para o slot do 1º alvo ± 1 e a lista de alvos (dano = HP atual − HP do pacote; 0 = MISS); o resto segue o [motor do combatente](#-motor-do-combatente-0x007f3df0); `0x69` sai quando o ator volta ao slot (ou morre atacando) |
| Captura | S2C `0xB3` (744 B) | `0x00af9a30`, `0x00ae8e40`, `0x00b4e550` | Até 3 tentativas (`CapturesUsed < 3`), cursor `Interface\cursor_capture.spr` (`0xb`) + aviso central `text[0xede]`, erros de validação `0xb2e..0xb32`, sons `be_dgcapt` + `be_captwin`/`be_captlose` (atrasado) e inclusão do capturado na party (`0x00b5a7d0`) |
| Invocação / Evolução | S2C `0x64` (720 B), `0x9E` (8 B), `0x80` (696 B), `0x81` (720 B) | `0x00afa2c0`, `0x00af9e30`, `0x00ae9ac0` | Invocado entra correndo (`0x00ad0300`) e o `0x69` sai **na hora**; evolução escolhida (`0x81`): efeito `0x01`, som 6 e `0x69` na hora; evolução por nível (`0x80`) e fim (`0x84`) ficam guardadas até o digimon parar ([evolução](#-evolução-em-batalha)); valida EVP (30/50/60, erro `0xda2`), atalhos `Shift+Q/A/Z` |
| Card Slash | C2S `0xA0` / `0xA1` (98 B) | `0x00b598c0`, `0x00b59ef0`, `0x009b8ac0`, `0x00b4e550` | 3 slots de batalha + dropdown 6 linhas com ícones `Sprite\nc_001.spr` (`Card_Info_US.dat` col. 11), contador superior esquerdo `GUI\dr2_main_001_013.spr` (limite padrão `20`) e sincronia de pilha no consumo |
| Recompensas e fim | S2C `0x6E` (32 B), `0x70` (696 B), `0xB1` (1252 B), `0x84` (696 B), `0x6D` (1 B) | `0x00abecd1`, `0x00ab9df0`, `0x00b4e550` | Ver [fim de batalha](#-fim-de-batalha-0x00b4e550) |
| Volta ao campo | C2S `0xB4` (710 B = 696 + 14) × digimon | `0x00afdd70`, `0x00ada540` | Imprime `text[0xd9e]` (amarelo), envia `0xB4`, restaura mapa/BGM/minimapa e aplica fade de 14 quadros (`100..113`) |

## ✅ Motor do combatente (`0x007f3df0`)

Cada digimon roda a própria lógica por passo de 30 Hz (`BattleCombatant.Tick`), na ordem do original: Team B, tamers, Team A (`0x00afde90`); depois, num segundo laço, o avanço de quadro (`0x00afe1c0` → `0x007f4cf0`). Os dois laços param enquanto toca um Card Slash (`+0x2cfd`).

1. **Fila de comandos** (`0x00859340`, um comando por centro de célula): `6` ataque, `9`/`10` skill (correm até a célula de ataque com estado 5 e passo de ação 1/2/3), `7` golpe (no alvo).
2. **Máquina de estados** (`0x007f4080`): parado (`+0x149 < 4` ou `0x11`), o passo de ação (`+0x208`) inicia o ataque (6), a skill (9/10), a esquiva (4 → volta 4) ou a volta ao slot (correndo, passo 10); no passo 10 já no slot envia **`C2S 0x69`**. No fim da animação: ataque → parado a partir do quadro 6 (0 para 0x83/0x84/0x365); skill → parado do quadro 3 (melee) ou 0 (ranged); Hurt → parado, ou Dead se o golpe era letal (`+0x210 = 8`); Dead congela no último quadro e, se morreu atacando (`+0xb18`), envia o `0x69`; Walk/Run voltam ao quadro 0.
3. Parado fora do destino → estado 5 (corre).
4. **Coreografia por espécie** (`0x007f55d0` ataque, `0x007ff330` skill 1, `0x0082a030` skill 2, ~400 KB de código): em quadros dados, efeitos (`0x00a1b670`), sons, o impacto (`0x007f3b00`, passo de ação 8 + efeito do golpe), deslocamentos de pixel, saltos de célula (`0x0085e8e0`) e a escuridão de tela (`+0x18394`/`+0x18397`). Extraída por `tools/re/extract_battle_choreography.py`, que executa cada função com um emulador x86 simbólico (`tools/re/x86sym.py`) para cada espécie, direção 3/7, quadro e sub-passo, e grava `Features/Battle/battle-choreography.bin` (embutido): ~99 % dos casos; ramos em `rand() % 2` guardam as duas variantes (sorteio no início da animação). Sem entrada: caso padrão (ataque e skill 1 no quadro 7, skill 2 no quadro 8).
5. **Entrega dos golpes** (`+0xad0`): do impacto em diante, um alvo por quadro novo recebe o comando 7 (dano, efeito do impacto, tipo).
6. **Golpe no alvo** (`0x00859340` caso 7): dano 0 → popup `0`; MISS/HIT esquivam (1 célula para `(−1, +1)` do slot, som 4; espécie 0x313 não sai), outros tipos tocam o som 0x14; MISS com HP < 1 → Dead; dano > 0 → popup, efeito no alvo em `(x, y − altura + 0x23)`, som pelo efeito (`0x24..0x26` → 3, `0x2a/0x2b` → 0xf0, `0x34` → 0xf4, resto → 2), HP − dano e Hurt (7).
7. **Movimento** (`0x0085e5b0`): velocidade-base por direção × 4 correndo, × 2 andando; ao chegar → estado 1. A célula só muda no centro (`0x0085e940`).
8. **Barra local** (`0x0085dfd0`, só digimon do jogador): a cada 30 ms parado e com as barras liberadas (`S2C 0x69`), soma `⌊min(50, (4 − 2,5/L)·4 + AGI/25)⌋` enquanto abaixo do máximo (pode passar uma vez), senão trava no máximo; agindo ou andando não conta e não zera o relógio; morto = 0. Com `+0xd24` (Haste) as duas travas caem: enche agindo, andando e depois do `0x68`. Cada passo lógico recebe o próprio tempo nominal (`início + n·1000/30`), senão passos seguidos no mesmo quadro contam 0 (o resto de `/30` é descartado) e a barra local atrasa. No mapa `'k'` com o buff `0x84` de nível `0x15..0x18` (ver "Buffs do tamer"), o passo é dividido por 4.
9. **Quadros** (`0x007f4cf0`): cada quadro dura o atraso do `.ani` + 1 passos (2 + 1 para as sprites 0x11b, 0x11c, 0x15d, 0x343, 0x360; estado 0x0f: 2).

- **Célula de ataque** (`BattleAttackCells`): base = slot do alvo ± 1 (`0x00af4f60` linha 1974), depois a tabela da espécie: ataque `0x0085c1cc` → 73 casos (`0x0085c0a4`), skill 1 `0x0085c760` → `0x0085c584`, skill 2 `0x0085cd14` → `0x0085cb24` (deslocamentos por direção, células fixas como (8, 13), ou 3 células para o lado do ator). As tabelas saem de `tools/re/extract_battle_attack_cells.py` e `tools/re/extract_battle_skill_cells.py` (o segundo executa cada caso de skill para as direções 3 e 7). Depois da tabela: skill de alcance 2 fica 3 células antes, do lado do ator (empate vai para trás em direção 7); skill 1 das espécies 0x34, 200, 0x291 e skill 2 da 0xbd tocam no lugar; ajustes fixos de 0x12, 0x84, 0x365, 0x90, 0x36f, 0xae, 0xba, 0x94, 0x65, 0x83, 0x34c (skill 1) e 0xbb, 0xc6, 0x161, 0xd1 (skill 2).
- **Popup** (`0x0085e380`, `0x00a11d50`): um por digimon, passos 0..0x30. Dígitos da direita para a esquerda (0x21 px): passos 1..6 saltam (`0, −9, −10, −1, 2, −16`), 7..18 ficam 10 px acima, do 19 em diante sobem 2 px/passo com alpha `0x56 − 3·passo` e fase `passo − 13` ciclando 6..9. Texto HIT/MISS/CRIT entra nos passos 6..9 e fica em (+16, −12), some com `0x32 − passo`.
- **Efeitos** (`BattleEffectSprites`): id → sprite de `0x00a26ab0` (`tools/re/extract_battle_effects.py`, 1677 ids). Movimento por id (`tools/re/extract_battle_effect_motion.py`, init `0x00a1bf04`, update `0x00a9f7ec`, desenho `0x00a47e80`): quadro inicial/final em função do nº de quadros do sprite (ex.: metade por direção nos `_sa`), velocidade (o quadro dura velocidade + 1 passos; padrão 2; alguns ids usam o atraso do quadro atual do dono, `+0x186`), posição na tela `(X do dono ou do início) − câmera + k + metades·W/2`, blend (aditivo modo 5, colour-key, alpha). O update roda antes do desenho: o primeiro quadro desenhado é o seguinte ao inicial.
- **Linhas do tempo exatas** (`BattleEffectTimelineTable`, `battle-effect-timelines.bin`, `tools/re/extract_battle_effect_timelines.py`): o extrator roda o init uma vez e, a cada passo, o update e o desenho com o nº de quadros real do sprite, até o update apagar o efeito (`0x00aa1f30`). Por passo ficam o quadro (−1 = não desenha), o blend, o alpha e a posição `(X do dono ou do início) − câmera + metades·W/2 + k`. Cada par é gravado para os atrasos de quadro do dono (`+0x186`) de 0 a 5, que cobrem 99,7 % dos quadros dos `.ani`, e cai num de três modos:
  - **0, por passo:** o atraso não muda nada (222 pares; ex.: `0x24`);
  - **1, por avanço:** o atraso só dá o ritmo. Cada estado dura d + 1 passos e o 1º dura d + c; com d + c = 0, o 1º é pulado. O cliente anda com o atraso atual do dono (contador começa em −c) (164 pares; ex.: `0x2` com c = 0, `0x7f`/`0x80` com c = 1);
  - **2, por atraso:** uma linha do tempo por passo para cada d de 0 a 5 (1975 pares). É o caso dos ids que passam pelo trecho comum `0x00a9f6c2` (≥ `0x28a`, `0xfe..0x102`, `0xe5..0xe7`, `0x244`). Ali, se a velocidade `+0x28` difere do atraso do dono, `+0x26` e `+0x28` recebem o atraso; depois o quadro anda e o efeito some no quadro final. Alguns casos ainda reescrevem a velocidade a cada passo (ex.: `0x100`: `(quadro + 1) & 1`). Também entram aqui efeitos com fases invisíveis de duração fixa.
  - ❓ No modo 2 o atraso é o do dono quando o efeito nasce (o original lê a cada passo), e atrasos acima de 5 usam 5. Sem dono, o atraso é 2.
  - Ficam de fora 993 pares, que usam o `EffectMotion`. São 780 em posição constante na tela (Card Slash e banners, já tratados à parte), 119 com câmera fora do padrão, 52 sem âncora, 24 com quadro não constante ou vários desenhos, e 18 com saltos que o emulador simbólico não segue.
- **Escuridão de skill** (`0x00b498d0`): com `+0x18394` ligado e a opção `card` (`option.ini`), o mundo escurece `max(1, +0x18397)` (mesma escala do fade de volta) antes dos efeitos.
- **Mortos** (`0x007e79d0`): alpha `0x19 − 3·quadro` até 10/32 (0xfe/0xff/0x3f2 até 0; 0x141..0x143 invisíveis). Capturado: alpha `0x20 − x`, +2 por desenho, e sai da batalha em `0x20`.
- **Barras e anel** (`0x00a13e60`, `0x00a0d340`): Team A 3 barras em `y + 13` (vivo e parado), Team B 2 barras em `y + 10` só sob o mouse; `effect_turn.spr` aditivo sob o ativo, animado quando `+0x8bc ≥ +0x8e8`.
- **Captura** (`0x00af9a30`, `0x00a4b1a3`): efeitos 0x7a + 0x79 no alvo, som 0x12 (o `0x00af9a30` não manda `0x69`); no quadro 0x15 do 0x79: sucesso → 0x7b, "Taming success", som 0x11 e o alvo some aos poucos; falha → 0x7c, "Taming failure", popup 0 e som 0x16.
- ✅ **`0x69` da captura**: quando o efeito 0x7b ou 0x7c **termina**, o laço de efeitos (`0x00a49b10`, tabela de saltos `0xa9f7ec` indexada por id − 1, entradas 0x7b/0x7c → `0xa4b2f4`; quadro ≥ total de quadros → `0xa4b409`) manda `C2S 0x69`. Nas capturas (sessão 56, conexão 108) ele sai 2,36 s depois do `0xB3` de falha e o servidor só então responde `S2C 0x69` e retoma as barras. O servidor (`Battle.Capture`) fica em `Phase.Animating` esperando esse `0x69`; sem ele a batalha congelava. Sem o sprite do efeito (ou do feixe 0x79) o cliente novo manda na hora.

## ✅ Layout do `0x67`

Entradas de 136 B (0..4 time que age, 5..9 o outro), depois o trailer (`0x00af4f60`):

| Offset | Campo |
|---|---|
| 0 | serial (16 B) |
| 16 / 20 / 24 / 28 | HP, VP, EVP, barra |
| 36 / 37 | tipo de ataque (≠ 0 = ator), resultado no alvo (1 HIT, 3 MISS, 4 CRIT, 5 especial) |
| 40..51 / 52..63 | cards ativados por slot / quantidade restante |
| 64, 68 | Characteristics de ataque que ativaram (`attribute_us`; 0 e 100 = nenhuma) |
| 72, 76 | Characteristics de defesa que ativaram |
| 80..95 | Characteristics exclusivas, EC (`ec_attribute`/`ec_battle_attribute`) |
| 96 | Characteristic adicionada (`add_attribute`, ids < 10 000 × 10 000) |
| 134 | ações na batalha (u16) |
| 1360 / 1364 | lado que age (1 inimigo, 2 jogador), skill |
| 1368..1370 | Card Slash por slot (✅ 1 = card do slot ativou; capturas 56/58) |
| 1371 | fonte de dano (`+0x3735`) |

- **Card Slash** (linhas 380-470): o maior dos 3 bytes escolhe a animação. 1/2 → `6` (colour-key) + `5` (aditivo), e na Battle Zone (`0x00b39760`, linhas 7..12 da tabela de servidores) também `8..0xd` (❓ update/desenho próprios não extraídos, não tocados); `0x0b..0x14` → par de skin `0x0e + 2·(n − 0x0b)` e o seguinte (RK1..RK6, MK, US, UF, Emotional Runaway); 3..10 só o som. Ids `6..0x21` usam o init `0x00a1bdaa` (centro de 800×600, velocidade 1, liga `+0x2cfd`); pares desenham como o 6, ímpares como o 5. Antes o cliente disparava o slash só por haver card na entrada, e o servidor mandava os bytes zerados.
- **Fonte de dano** (`DamageFonts`, `tools/re/extract_damage_fonts.py`): 48 conjuntos de `0x00a151b0` (número, texto, marca `_ef`); acima de `0x2f`, o 0. Conjunto 2 (`old`) sobe 2 px por passo na entrada e 10 px por passo na saída (alpha `0x32 − passo`); a partir do 5, um quadro por glifo (dígito; dígito + 10 em CRIT/especial; texto 0 HIT, 1 MISS, 2 CRIT, 3 especial) e a marca à esquerda dos dígitos em CRIT/especial. ❓ O servidor ainda manda 0 (item cosmético sem suporte); ❓ a troca do número por `+0xb14` não foi portada.
- **Tipo do golpe por Characteristic** (`+0x2d08`, linhas 2598-2614): com dano e sem MISS, a última Characteristic de ataque do ator vira especial (Double Attack `0x1d`) ou CRIT (Stroke 4, Sniping `0xc`, Sharpshooter `0x14`).
- **Characteristics** (`CharacteristicTable`, nomes com os `Language\*_US.bin`): add_attribute (offset 96) e as de ataque do ator imprimem `text[0xdb8]` ("%s's characteristic %s is activated.") em `(0x7c, 0xff, 0)`; as de defesa de um alvo atingido em `(0x7c, 0xfc, 0)`. Efeito por `0x00ad05b0` no digimon (`0x174..0x195`, `0x1b8`, `0x1e4`, `0x1e5`; velocidade 2, aditivo, `x = X − W/2 ± 5`, `y = Y − H/2 − 0x32/0x2d`, variações em `0x195`/`0x1e4`/`0x1e5`); os de ataque seguram os digimons (`+0x2cff`) até o último quadro. ❓ O nome pela tabela `0x13` (`0x0071c5d0`, balão dos monstros) não foi portado.
- **EC** (linhas 1333-1430 e 2864-2900): texto `0xdb8` na cor do lado e o banner (`0x00ad0aa0` → `0x00a1b480`): `Effect\` + coluna 6 da `ec_attribute`, velocidade 1, colour-key, em `(0, 0x96)` da tela (`(0, 0)` para os ids de `BattleEffectSprites.BannerAtTop`, `0x00a24680`), escuridão 7, som `0x312`; segura digimons e o contador de fim (`+0x2d14`/`+0x2d15`) até acabar. Greed devolve os Card Slash da ação; Sloth zera a barra local do alvo quando o servidor manda 0; 100 aparece como `0x14` (Alpha inForce). ❓ No alvo, `0x34`/`0x3b` somam um valor não identificado; `0xc5` liga `+0x3f58` (uso desconhecido).

## ✅ Buffs do tamer (`+0x4078`)

- **Origem:** cauda do `S2C 0x02` em 1860 (offset `0x19b8` do pacote), 35 entradas de 8 bytes, copiadas por `0x00b5bb50` (chamado de `0x00abbd50`) para `[DAT_011584f0]+0x4078`. Nenhuma outra função escreve na lista. Medalhas/moedas (1844 → `+0x4070`/`+0x4072`) e o relógio (1852) vêm logo antes.
- **Entrada:** código (u8), nível (u8), 2 bytes zerados, u32 (❓ hora de expiração, pelos valores: `0x6b02f560`…). Código 0 = vazia. Nas 104 capturas do `0x02` aparecem `0xfa` (níveis `0x11`, `0x15..0x18`, `0x1b`), `0x31` (nível `0x0c`) e `0x2b`; nenhum `0x84`, `0x82`, `0x8c` ou `0x90`.
- **Uso em batalha:**
  - barra local (`0x0085dfd0`): no mapa `'k'` (`0x6b`) com um buff `0x84` de nível `0x15..0x18`, o passo de 30 ms é dividido por 4 (`>> 2`);
  - limite de Card Slash (`0x00afb2a0`): ver acima.
- ❓ O emulador não tem sistema de buffs: o servidor manda a lista vazia. O significado dos códigos (e os ícones W/E do HUD, `docs/cliente/cena-jogo.md`) segue sem dados.

## ✅ Sincronia das barras (cliente × servidor)

O cliente não trava a ação: ele manda o `0x35` e o servidor executa quando a barra **dele** chega a 500. A barra que o jogador vê é a local (`+0xac0`). Para a ação nunca sair antes da barra visual encher, o servidor tem de começar sempre depois do cliente.

- **Abertura:** o cliente manda o `C2S 0x69` no mesmo quadro do `0x63` e só começa a contar depois da corrida de entrada: 17 passos (~567 ms), mais 1 para acertar o relógio. No original, o `S2C 0x69` saía ~330 ms depois do `C2S 0x69` (mediana 327 ms, 167 batalhas) e a barra do jogador começava ~520 ms depois dele (mediana 522 ms, 146 amostras). O servidor usa 850 ms a partir do `C2S 0x69` para o jogador e 410 ms para os selvagens (mediana 80 ms depois do `S2C 0x69`).
- **Retomada:** ~190 ms depois do `S2C 0x69` (mediana 190 ms, 1160 amostras); o cliente volta a contar ao receber o `0x69`.
- **Modelo do servidor:** a barra enche em contínuo (`6·step` por 200 ms) desde o início e é amostrada a cada 200 ms. O 1º `0x6B` vem com valor parcial, como no original (ex.: 103 com step 19; 1 logo depois da retomada).
- **Cards e EC no `0x67`** (`0x00af4f60`): todo `0x67` desliga `+0xd24`. Jumper ROM (`0x34`, se `+0xd24` ainda está desligado) deixa a barra do ator em `max/2`; Haste/Haste X/Ladder (`0x51`, `0x77`, `0x2711`, `0x2712`) ligam `+0xd24` e zeram a do ator. Na lista EC do ator (`+0x50`, 4 ids de `ec_attribute`/`ec_battle_attribute`): Quick (`0x11`) e Ulforce (`0x27`) põem 500 em `+0xac0`/`+0x8bc` dos outros digimons do time que age, se for o nosso; Ulforce e Fastest Speed (`0xa8`, o próprio ator) ligam `+0xd24`. O servidor espelha o Haste: zera a barra do ator e deixa as barras do jogador enchendo até a próxima ação, sem esperar o `ResumeDelay`.

## ✅ Correntes de combo (`0x007f4080` passo 9, `BattleCombo`)

- **Volta pulando:** Renamon (`0x34`, `0x291`) e Lord Knightmon (200), quando o estado anterior (`+0x148`) é a skill 1, vão direto ao slot (`0x0085e8e0`) e passam ao passo 10, sem correr.
- **`0x67` guardado** (`0x00af4f60` linhas 337-352): se nada está guardado (`+0x3e7d`) e um buffer está armado, o pacote vai para ele e não é tocado. Buffer A (`+0x33b8` → `+0x33bc`): armado pelo EC 100 (Alpha inForce, mostrado como `0x14`). Buffer B (`+0x3918` → `+0x391c`): armado pelos cards de chefe `0x254` (Marionete), `0x298` (Piemon), `0x2a0` (Apocalymon), "ataca mais uma vez".
- **Repetição no passo 9:** Alphamon Ouryuken (`0xe2`, `0x3f3`) toca o A e Pinochimon (`0xb2`), Piemon (`0xb5`) e Apocalymon (`0x11e`) tocam o B, em vez de voltar: limpa os alvos (`0x007f37a0`), liga `+0x3e7f` (o ator mantém a barra), chama o handler do `0x67` com o pacote guardado e desarma o buffer. No passo 9 seguinte, com `+0x3e7f` e o buffer desarmado, esvazia o buffer e volta correndo. O pacote guardado segura o contador de fim (`+0x3e7d`); quem morre no fim da skill o descarta (linhas 249-282). ❓ Sinduramon (`0x321`) mantém `+0x3e7d` sem repetição aqui.
- **Servidor:** o Alpha inForce do Alphamon Ouryuken (texto do EC 20: 15 % no ataque, 30 % na skill) manda o EC 100 e um segundo `0x67` no mesmo alvo. ❓ O dono do EC é suposição (nome); não há chefes com os cards do buffer B no emulador.



## ✅ Rota ao correr (`0x0085dda0`)

- **Quando roda:** é a vtable `+0x28` do digimon de batalha (`0x01007310`), chamada por `0x007f3df0` enquanto a célula não é o destino.
- **Ramo:** os digimons de batalha nascem com `+4 = 0` (`0x00ad01a0`, `0x00ad0343`), então caem no 1º ramo.
- **O que faz:** no centro da célula (`0x00b35f00`), o A* do mapa de batalha (`0x00b43200` → `0x00b430f0`, o mesmo `FieldPathfinder` do campo) dá a 1ª célula, e o digimon vira para ela (`0x007f3880`).
  - O A* usa 8 vizinhos, células andáveis, o destino sempre passável e profundidade ≤ 25.
  - Sem caminho, o destino vira a célula atual e ele para.
- **Mapa:** o `GameScene` monta o A* (`BattleState.Route`) com o mapa de batalha carregado. Enquanto ele não carrega, segue a linha reta.
- **Conferido nos 81 mapas de batalha do pacote:**
  - em 79, as 10 células de slot são andáveis;
  - `bs_map1` (7,12) e `mugen_battle_06` (5,14) têm um slot bloqueado, alcançável porque o destino é passável;
  - em um mapa, uma entrada não chega ao slot, e o digimon para nela, como no original.

## ✅ Evolução em batalha

Três pacotes trocam a forma de um digimon na batalha (despacho: tabela de bytes `0x00acb6a4` → saltos `0x00acb2c4`, índice = opcode − 2):

- **`0x81`, evolução escolhida** (`0x00af9e30`): aplica o bloco de 696 bytes (`+0x800`) na hora, `+0x149 = 1` sem reiniciar o quadro, barra local `+0xac0 = 0`, efeito 1 no digimon (dono = ele; direção −1, igual nas duas direções da tabela de movimento), som 6 e `C2S 0x69`. Apocalymon (`0x11e`) liga `+0x3e7c`, desligado se algum objeto da lista `+0x308` for `0x11e` (❓ uso desconhecido). Os contadores internos `+0xab8`/`+0xb00..+0xb0c` são zerados (não aparecem). ❓ O balão do tipo 6 (`0x00782260` → `0x00a16c10`, mesmo mecanismo do balão da tabela `0x13`) não foi portado.
- **`0x80`, evolução por nível (L21/31/41)** (`0x00afa0b0`): só em batalha, guarda o bloco em `+0x530` com `+0x528 = 2`. **Nada aparece e nenhum `0x69` sai**: o servidor manda o `0x80` antes do `0x67`, no meio da ação.
- **`0x84`, status do fim** (`0x00afb1b0`): guarda com `+0x528 = 1`.

O bloco guardado é aplicado no fim de cada passo do motor (`0x007f4080` linhas 321-354, `BattleCombatant.AfterFrameEnd`), com o digimon parado (estado < 4 ou `0x11`) e sem passo de ação:

- `2` → `0x007f3980`: aplica o bloco, efeito 1, som 6 e a linha `"%s Evolution Succeeded"` (nome novo) em `(0xff, 0x9f, 0xec)`. ❓ Em seguida o original manda `C2S 0x7b`/`0x7c` (enciclopédia, `0x00ae3e10`/`0x00ae3f50`, uma vez cada); o cliente não tem sessão global e não manda.
- `1` → `0x007f3a60`: só uma espécie diferente é aplicada, com efeito 1 e som 6 (a volta à forma-base); com a mesma espécie o bloco é descartado.

Depois, estado `0x11` se a espécie tem a animação, senão 1.

- ✅ **O líder que luta é o parceiro do campo** (`0x00afb2a0` → `0x00866c30`): o objeto do digimon do tamer (`tamer+0x308`) entra na lista `+0x330` da batalha e é recarregado com `0x00b232b0` (`.ani` da espécie). Por isso a forma com que ele termina a batalha (aplicada pelo `0x81`, `0x80` ou `0x84`) continua no mapa. O cliente novo tem objetos separados e copia a espécie final do líder para o `FieldParty` na volta (`ChangePartnerSpecies`, F2 do [plano](../planos/campo-e-janelas.md)). Sem aura o servidor manda o `0x84` com a forma-base e o mapa volta ao rookie; numa fuga não há `0x84` e o mapa fica com a forma em que o digimon estava (igual ao original). ❓ Um bloco ainda guardado quando a batalha fecha seria aplicado pelo original já no mapa (efeito 1 e som 6); aqui o mapa pega a espécie direto.

Até este port, o cliente aplicava o `0x80` na hora e mandava `C2S 0x69`, o que fazia o servidor retomar as barras enquanto o golpe ainda animava.

Servidor (capturas, 3 evoluções escolhidas): a forma nova chega com HP e VP cheios e o EVP não muda (`Digimon.EvolveTo`); ordem `0x68` → `0x81` → `0x35` 3.

## ✅ Fim de batalha (`0x00b4e550`)

- `S2C 0x6D` (despacho, `0x00abecd1` → `0x00ab9df0`): 1 → vitória, 2 → derrota, 3 → fuga (texto `0xbb1`, branco); acima de 3, antes as linhas `0xbae`, `0xb2a`, `0xbb0` (fim anormal) e depois a fuga. 0 segue `+0xd20`: 3 (todo `0x67`) → vitória se todos os inimigos saíram, derrota se todos os nossos, senão fuga; 2 (nossa fuga, `0x00afaae0`) → derrota; 1 (fuga de inimigo) → fuga.
- **BITs** (`0x6E` no despacho, `0x00abe8f0`): a EXP positiva vai para `+0x258` e os BITs para `+0x260` do digimon; sem passo de ação, ele ganha o passo `0x0d`. `0x00afde90` mostra `text[0xafa]` (cinza) e o som `0x0d` quando ele está parado com passo 0; o contador de fim zera o passo `0x0d` em `0xf0`. Assim o atacante mostra ao voltar ao slot e os demais no fim. ❓ O original só imprime com `[DAT_01158508]+0x1a8 == 1` (opção não identificada).
- O contador (`+0x34c`) começa em 200 e sobe a cada passo, exceto durante Card Slash. A marca entra num passo que depende da animação do último ator (`+0x7a0`): 280 por padrão; 290/300/310/320 conforme o número de quadros (25..34, 35..38, 40..44, ≥ 45); 300 para 0xb5; 360 para 0xfe/0xff/0x3f2 em skill 1; 290 para 0xe1 em skill 2.
- Vitória: para a música, efeito 0x59 (`effect_winmark`) e som 0x0b; derrota: 0x5a (`effect_defeatmark`) e som 0x0c; centralizados em 800×600. A marca anda 1 quadro a cada 2 passos, segura o quadro 8 (vitória) ou 3 (derrota) por mais 0x28 avanços; a de vitória some a partir do quadro 12. Fuga: sem marca.
- A batalha fecha quando o contador passa de 0x18d **e** a marca terminou (`+0x18395`). Volta: contador 100 → 0x71 com escuridão `min(8, (0x74 − (c + 1)) / 2)`.


## ✅ Cards de monstro e casos especiais do `0x67`

- **Card de monstro:** coluna 29 da `card_info` = 0 (`+0x90`); são 335 cards de chefe.
  - No ator (`0x00af5b44`) e no alvo (`0x00af8047`), escreve a linha do `M_Pattern_Message` em magenta `(0xff, 0, 0xff)`.
    - A busca é `0x00782470` por (espécie, mapa, card), e depois por (espécie, 0, card).
    - Tabela: card | mapa | espécie | ? | texto, com o `Language\M_Pattern_Message_US.bin` (card | mapa | espécie | texto) por cima.
  - Não ecoa "'%s' used card" e não custa Card Slash ao jogador. Antes, um card de chefe tirava 1 do nosso contador.
- **Cards de monstro do ator** (`0x00af5d12..0x00af5e43`), aplicados a cada digimon do outro time (`0x00af76c0..0x00af7d10`):
  - `0x1fe`, `0x212`, `0x283`: barra local acima de 1,5 × a do pacote cai para ela;
  - `0x209`, `0x221`: perder HP segura a barra (`+0xac4`); sem isso, a espera conta para baixo (`+0xac6`) e termina em 0;
  - `0x247`: as duas coisas acima;
  - `0x2b1`: perder HP segura a barra por mais 100 pacotes;
  - quando o alvo é nosso, custam Card Slash: `0x234` −3, `0x255` −1, `0x25e` −8, `0x2f3` −1;
  - `0x254`, `0x298`, `0x2a0` guardam o próximo `0x67` (correntes de combo).
- **Cards de monstro do alvo** (`0x00af818e..0x00af8353`):
  - `0x259`/`0x260` seguram a barra do ator;
  - `0x279` tira 2 Card Slash se o ator é nosso;
  - `0x281` devolve os Card Slash gastos no mapa `'w'` (`+0x3e78`, que soma cada slash nosso nesse mapa e zera quando um alvo não tem o `0x281`).
- **Barra segurada:** `0x0085dfd0` não enche, mas o relógio anda (`BattleCombatant.GaugeHeld`).
- **Xuanwumon (`0xcc`) no mapa `'u'` (0x75), do lado inimigo:** os pares (card, fase) dos bytes 110..133 da entrada trocam os cards por textos em magenta.
  - Atacando (`0x00af59ad`): fase 1/2/3 × 589/590 → `0xdbc..0xdc1`.
  - Defendendo (`0x00af7d6b`):
    - fase 3: 589/590 → `0xdc0`/`0xdc1`;
    - fase 2: `0x24b` → `0xdcd`, `0x24c` → `0xdce`, `0x24f` → `0x10d7` (e −2 Card Slash se o ator é nosso).
- **HP/VP/EVP do próprio ator** (`0x00af5713..0x00af592a`, vivo):
  - HP menor: aplica na hora com popup HIT (e MISS se o byte 37 é 3);
  - HP maior: `text[0xdb9]` com o ganho;
    - com a característica adicionada 3002 e HP não cheio, usa o valor dos bytes 104..107;
    - efeitos 0x77/0x78 e som 0x17;
  - VP/EVP maiores: `0xdba`/`0xdbb`;
  - tudo em amarelo.
  - ❓ `+0x268 != 0` pula tudo isso (flag não identificada).

## ✅ Itens em batalha: não existem no v322

- Não há ícone de item no `0x35`. Os seis lugares que mandam o `C2S 0x35` são: ataque (`0x00ae89b0`), captura (`0x00ae8e40`), invocação (`0x00ae9530`), fuga (`0x00ae9a00`), evolução (`0x00ae9ac0`) e o ícone 3 (`0x00ae97f0`, ver abaixo).
- O único que manda o `C2S 0x41` é `0x00ae73f0`, e quem o chama é o inventário, a barra rápida e as janelas de confirmação, sempre com o digimon líder.
  - Inventário (`0x00b2a130`): com `[0x01158504]+0x80 == 2` (modo batalha), escreve `text[0xabd]` ("You can't use it during battle.") e não manda nada.
  - Barra rápida (`0x00b06880`): também exige `+0x80 != 2`.
  - O clique em digimon na batalha (`0x00b4c1a0`) só ataca, captura ou seleciona; a Taming Net desse arquivo é o ramo do mapa.
- Isso bate com as capturas: nenhum `C2S 0x41` dentro das 167 batalhas.
- O servidor já recusa o `0x41` em batalha com `0xC3` (`[RequiresState(Idle)]`, teste `Net_cannot_be_used_in_battle`).
- ❓ Quando o inventário do cliente ganhar uso de item, ele deve mostrar o `0xabd` em batalha.
- ❓ Ícone 3 (`0x00ae97f0`, painel do time `0x00b68870`):
  - manda ação 2, ícone 3, o serial do membro clicado e nenhum alvo;
  - só passa se `0x00ad2e70` aceitar: ela acha o ativo (`+0x79c`) na lista `+0x330` e olha `+0x180 == 8` nos outros;
  - não aparece nas capturas, o servidor não trata (`Unhandled BattleIcon`) e o cliente não manda.

## 📋 Pendências após o merge do PR #53 (2026-12-04)

O sistema de batalha entrou no `main` com o que segue em aberto. Os detalhes técnicos estão nas seções abaixo e em [mecânicas da batalha](../mecanicas/batalha.md).

- **Testes em jogo não feitos** (o dono testou barras/Haste e os efeitos exatos):
  - Card Slash normal e limite com D-ark, fonte `[FONT]`, MISS/CRIT, BITs, fuga;
  - Characteristics (Seadramon, Leomon, Huanglongmon); correntes de combo (Renamon skill 1, Alphamon Ouryuken);
  - evolução escolhida, por nível (L21/31/41) e a volta no fim;
  - cards de chefe e Xuanwumon (mapa 'u'); rota ao correr com obstáculo; abertura (`0x69` em 330 ms); skill dos selvagens Veteran/Beginner;
  - barra lenta no mapa `'k'` e buffs do limite de Card Slash (sem amostra: o servidor manda a lista de buffs vazia).
- **Dá para fazer sem dados novos:**
  - atraso do dono no modo 2 dos efeitos: portar o trecho `0x00a9f6c2` direto em vez de escolher a linha do tempo no início;
  - parte dos 213 pares de efeito que o extrator não segue (119 câmera, 52 sem âncora, 24 quadro/desenhos, 18 saltos);
  - ~1 % da coreografia e os eventos ignorados (câmera `+0x2cfe`, `+0x210`, `0x00858e60`, sons por objeto);
  - conjunto de sprites do popup por `+0x3735`.
- **Sem fonte de dados (❓):**
  - servidor: chance e multiplicadores das Characteristics (valores de projeto), EC e Characteristics adicionadas, fator de atributo, chance de acerto e de fuga, alvo dos selvagens, sistema de buffs;
  - cards 14/32/36/40/75/76/85/86/123/127/130-132/300/301; chefes do buffer B (Pinochimon, Piemon, Apocalymon), Sinduramon;
  - contador `+0x2d0c`; Leviamon `0xdc2`/`0xdc3`; balão tipo 6 (`0x00a16c10`); `0x7b`/`0x7c` da enciclopédia; ícone 3 do `0x35`;
  - Battle Zone (slash `8..0xd`, `+0x1d0`, modos do limite) e PvP (`+0x799`): o emulador não tem esses modos.

## ❓ Ainda não portado

- Coreografia: ~1 % dos casos não extraídos (cai no padrão); eventos ignorados: `+0x2cfe`/câmera (`0x00859290`), `+0x210`, `0x00858e60`, sons por objeto (`0x00a18c00`), cálculos opacos de célula. Âncoras de efeito em célula de alvo usam o centro da célula (❓).
- Efeitos: 2361 pares (id, direção) têm linha do tempo exata (ver "Linhas do tempo exatas"); os 993 restantes usam o `EffectMotion` (só 210 batem passo a passo; os sem modelo usam o padrão do registro: velocidade 2, centralizado, aditivo). ❓ Atraso do dono no modo 2 lido só no início.
- Correntes de combo de espécies especiais no passo 9 (`0x34`, `0x291`, 200, `0xe2`, `0x3f3`, `0xb2`, `0xb5`, `0x11e`, `0x321`).
- Conjunto de sprites do popup pelo byte `+0x3735` do `0x67`; sobrescrita do tipo de golpe por `+0x2d08` (cards).
- ✅ **Limite de Card Slash** (`0x00afb2a0` → `[DAT_011584f0]+0xe374`, cópia em `+0x2ce8`; `CardSlashCount`):
  - Digivice (`+0x3714`, a cauda do `0x02` em 4832):
    - sem Digivice, 20;
    - com o 1º efeito de código `0x26c`, 33;
    - senão, o valor do 1º efeito (`+0x3740` = registro +44).
  - Somam os efeitos de código `0x31` dos Spirits 1..3 (`+0x3c98`/`+0x3d04`/`+0x3d70`, cauda em 1520/1628/1736).
  - Buffs (`+0x4078`, ver "Buffs do tamer"): `0x82` nível 1 → o limite passa a 10; cada `0x90` → −7.
  - Soma o primeiro efeito `0x31` do Dark Card (`+0x3c2c`, cauda 1412). Esse é o teto `+0x2ce8`.
  - Depois da cópia para o teto, os buffs `0x8c` (nível `0x0f` → −7, `0x11` → −5) só baixam o contador inicial (`CardSlashCount.StartAdjustment`).
  - O servidor grava o `CardSlashLimit` dos D-arks como 1º efeito do registro (código `0x31` ❓, ausente das capturas; o cliente só lê o valor) e o `ExtraCardSlashes` com código `0x31`. Um D-ark sem limite leva (0x31, 20).
  - ❓ Não portado:
    - os modos Battle Zone/ladder (`[DAT_0135a2fc]+0x6d5`/`+4` → 20 ou 40);
- ✅ **Fonte de dano no servidor:** o byte 1371 do `0x67` é a coluna 14 do item `[FONT]` equipado (tipo 43) + 1; sem item, 0.
  - Exemplos: Sweet Candy 0 → `df_candy` 1; Old DR 1 → `df_old` 2; Halloween 6 → `df_2020Halloween` 7.
  - Nenhuma captura tem fonte equipada (o byte é sempre 0).
  - ❓ Com vários jogadores, usa-se a fonte do 1º participante.
- ❓ **Slash da Battle Zone** (`0x00b39760`):
  - Mapeado:
    - a cada `0x67`, os 6 slots `+0x18368` (esquerda, lado 1, do índice 2 para baixo) e `+0x18374` (direita, lado 2, do 0 para cima) recebem o ícone de cada card normal que ativou (coluna 11 − 1);
    - os bytes `+0x18380..+0x18385` recebem o tipo (coluna 2), mais `+0x18388` à direita (= `[+0x1d0]/2`);
    - os efeitos 8..0xd (`effect_cardslash_base_00.spr`) ficam em y = 200 e x = 100/180/260/500/580/660, avançam um quadro por passo e somem no quadro 17 (update `0x00a503e5`);
    - o desenho (`0x00a4583b..`) põe o quadro do slot e o ícone de `Sprite\nc_002.spr` em (+0xe, +0x18).
  - Não portado: o emulador não tem Battle Zone, e não se sabe o que é `+0x1d0` nem a origem exata das coordenadas de desenho.
- ❓ Contador `+0x2d0c` (característica adicionada da entrada, offset 96; `0x00af8880..0x00af8974`). Num CRIT (resultado 4, ou atributo 4/0x0c/0x14):
  - ids 10 100 000..10 109 999 dão +1 Card Slash (até o limite `+0x2ce8`);
  - ids 10 090 000..10 099 999 tiram 1 por digimon nosso atingido (5 se o ator for a espécie `0x120` com `+0x92c == 6`);
  - `% 10000 == 0xbbf` com resultado 2/3 tem outro ramo.
  - Não portado: falta saber o que é `bVar57`, e o servidor não manda característica adicionada.
- ❓ Leviamon: os textos `0xdc2`/`0xdc3` não aparecem como constante no `0x00af4f60` (devem vir do `M_Pattern_Message` ou de outra função).
- Lado `+0x799` (PvP): só o lado 2 (PvE) é montado.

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
