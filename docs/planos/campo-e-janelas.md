# Campo: fixes, equipamentos, janelas e pacotes pendentes

> PR `feat/client-field-windows` (aberto em 2026-12-04, depois do merge do PR #53). Pedido do dono: muitos fixes pequenos
> e o que ainda não entrou no cliente novo. Regra de sempre: **1:1 com a v322** (endereço do dump citado no código e aqui,
> ✅/❓), código em inglês, wiki em português, build e testes no devcontainer.

## Como trabalhar este PR

- **Fase A, RE (Opus):** para cada item, achar no dump (`work/re/v322/dump/decomp/`) e em `work/tools/proxy/captures.db` o que
  o original faz; registrar aqui e na página do assunto; marcar o item como "especificado".
- **Fase B, implementação (Sonnet serve, se a fase A deixou tudo especificado):** um commit por item, teste automatizado
  cobrindo o caso do bug, publicar em `work/client_test` para o dono testar.
- Ordem sugerida: fixes 1–4 (curtos, o dono vê na hora) → pacotes sem handler (a base das janelas) → janelas.

## Fixes

### F1. Painéis de missão (canto inferior esquerdo) não voltam depois da batalha — ✅ corrigido
- **Sintoma (dono, 2026-12-04):** a interface de NPCs de evento no canto inferior esquerdo (painéis com o botão que leva ao NPC; vem do inventário `0x03` no login) some na batalha, como deveria, mas nunca volta. Na primeira leitura entendi "NPCs no mapa" — esses ficam certos (teste `GameSceneTests.F1_table_npcs_*` mantido como regressão).
- **Causa (✅ `0x00aba0e0`):** o modo 2 (entrada na batalha) fecha a janela `0x17B` (`CWindow_QuestNotice`) e o minimapa; o modo 1 (volta) reabre as duas com `0x00b9a290(5)` e `0x00b9a290(0x17b)` quando `[DAT_0135a2fc]+6 == 0` (fora do BATTLE ZONE; senão `0x009b6030`). O cliente só reabria o minimapa. Agora `ExitBattleMode` refaz os painéis pelo inventário e abre a `0x17B`. Teste: `GameSceneTests.F1_the_quest_panels_*`.

### F5. Sair do jogo durante a batalha — ✅ corrigido
- **Causa (✅ `0x00b4c080`):** o Esc da cena só fecha a janela do topo ou abre a de saída (6, texto `0xecc`) com `+0x80 == 1` (modo campo); em batalha (modo 2) não faz nada. O cliente abria a saída em batalha. Teste: `GameSceneTests.Escape_in_a_battle_*`. ❓ O "Exit Game" do menu de opções não foi conferido em batalha.

### F2. Forma do digimon no campo não muda depois da evolução em batalha — ✅ corrigido
- **Causa:** no original o parceiro do campo é o próprio objeto que luta como líder (`0x00afb2a0` → `0x00866c30` põe `tamer+0x308` na batalha), então a forma final continua no mapa. O cliente novo carregava o sprite do `FieldParty` só na entrada. Agora `GameScene.ExitBattleMode` copia a espécie final do líder (`BattleState.FinalSpeciesOf`: forma atual ou o bloco ainda guardado) com `FieldParty.ChangePartnerSpecies` (recarrega o `.ani`, parado). Ver [batalha](../cliente/batalha.md#-evolução-em-batalha). Testes: `GameSceneTests.F2_*`.

- **Sintoma:** com aura equipada, o digimon evolui em batalha e continua evoluído, mas no campo aparece na forma rookie.
- **Pista:** a batalha aplica o `0x80`/`0x84` no `BattleCombatant` (forma guardada `+0x528`). O campo desenha o parceiro pela party do `session.Character` (`FieldParty`). Provavelmente o `S2C 0x84` (`0x00afb1b0`) ou o `0x80` não atualizam a party da sessão, ou o seguidor não recarrega o `.ani` da espécie nova.
- **Conferir:** o que o original grava ao fim (`0x007f3a60` aplica a forma; o campo lê de `[DAT_011584f0]` party); se o servidor manda o `0x84` com a espécie certa quando há aura (que mantém a evolução).

### F3. Equipamentos não são carregados nem exibidos — velocidade ✅, roupas/traje ✅, asas/flutuante/emblema/luvas ✅ e aura ✅ (2026-12-04); troca ao equipar em aberto
- **Velocidade (✅ `0x00b4d290` linhas 350-386):** o estado do clique sai do traje, `tamer+0x3a80` = ItemId do slot **CostumeSet** (cauda 9 do `0x02`, byte 5708; o objeto do tamer é o pacote em `+0x2434`, conferido pelo Digivice `+0x3714` = byte 4832). Ids `75 010 501..89 999 999` são divididos por 10 000. `0x5cc9`, `0x1d69`, `0x1d6b`, `0x1d6c`, `0x6003`, `0x6017` → rápido (`0x0f`); `7601..7999` → rápido enquanto `+0x3a88` (o `+12` do registro, Unix de expiração) − agora no relógio do servidor ≥ 1, exceto `7610..7615`; o resto corre (5). `+0xc168 == 0` andaria (4), mas só `0x00b5a240` escreve nele, com 1. A física do `0x0f` (×4) já existia (`FieldEntity`). Os 20 itens `MoveSpeed` do `EquipmentEffects.xml` caem todos como rápido; o servidor aceita 200% e não gera `TooFast`.
- **`0x20` (✅ `0x00ae1130..0x00ae116a`):** o primeiro byte é o estado do comando (5 em todas as capturas, sem traje; `0x0f` com traje), depois `0`, x, y. O cliente agora manda o estado; o servidor lê e ignora.
- Código: `World/TamerSpeed.cs`, `FieldActions` (estado do clique), `MovePacketQueue`, `MoveCharacterRequest.State`. Testes: `TamerSpeedTests`, `MapEntryPacketTests`.
- **Visual (✅ `0x0099fb90`, tabela `Avatar`):** o boneco de papel do campo veste as roupas e o traje dos slots 2..9 da cauda (meia, sapato, calça, luva, camisa, jaqueta, chapéu, traje), com ids acima do limite de cada slot divididos por 10 000. Regras por peça em [cena do jogo](../cliente/cena-jogo.md#roupas-e-traje-do-tamer). Conferido contra o `avatar_us` real (413 linhas; 481 de 529 sprites existem no pacote, o resto não desenha, como no original). Código: `Startup/AvatarTable.cs`, `Data/TamerOutfit.cs`, `Data/TamerDresser.cs`, `TamerDoll` (partes em ordem, sombra do traje), `PrintfFormat` (`%0.2d`). Testes: `TamerOutfitTests`.
- **Efeitos (✅ `0x0099fb90`):** asas, flutuante e emblema (cauda 17/18/19, ids crus) e efeitos de luva, extraídos do binário por `tools/re/extract_outfit_effects.py` para `Data/outfit-effects.txt`; modos de mistura 2, 5, 14 e 15 no renderizador (`DrawInverseMultiply`). Regras em [cena do jogo](../cliente/cena-jogo.md#asas-flutuante-emblema). Código: `Data/OutfitEffectTable.cs`, `Data/TamerEffects.cs`, `TamerDresser` (partes com tipo: sombra, corpo, quadros, luva atrás/na frente). Testes: `TamerEffectsTests`, `TamerOutfitTests`.
- **Aura (✅ implementada, `fc4a34a`):** desenhada no campo, atrás do tamer. Código: `Data/TamerAura.cs`, `TamerOutfit.Aura`, `EntityDrawer.QueueAura`, `FieldParty` (fila: parceiro, aura, tamer). Testes: `TamerAuraTests`.
  - Id: jogador local `+0x36ac` = `+0x2434 + 0x1278` → ItemId do **slot 0 da cauda** (Aura, byte 4724); outros jogadores `+0x1d0`.
  - `0x00b5af10` (fila de desenho) chama `0x00abade0(id, tamer)`, que põe na fila do `DAT_0135a300` (`0x00a0cd80(tipo, entidade, x, y)`) um item de tipo 8..0x19 com chave y = y − 0xa5 (tipo 9: y sem desconto). O desenho (`0x00a0d340`, `0x00a108ed`): `0x00b569f0(quadro, sprite, x − 0xa0, y − 0xa5, modo 5 aditivo, alfa 0x10)`, quadro = `(short)entidade+0x182 % quadros` (✅ `+0x182` é o passo dentro da animação, zerado no fim dela por `0x00863b80`: o `FieldAnimator.Offset`). Ordem em `0x00b5af10`: parceiro (tipo 4), aura, tamer (tipo 3); a fila ordena por y e depois por ordem de entrada, então a aura_2 (chave = y do tamer) também fica atrás.
  - Sprites (`0x00a159a0`, `+0x2944 + 0x38·i`): tipo − 8 → `Effect\effect_aura_1..13`, depois `_21..25`.
  - Ids (`0x00abade0`): aura_1 0x193, 0x210; aura_2 0x194, 0x20f; aura_3 0x195, 0x211..0x217; aura_6 0x26ac; aura_7 0x22b; aura_8 0x239; aura_9 0x26ad; aura_10 0x26ae; aura_11 0x26af; aura_12 0x242; aura_13 0x26b0; aura_21 0x23aa, 0x5cc7; aura_22 0x23a1; aura_23 0x239a, 0x26ba, 0x23ab, 0x2ce; aura_24 0x2393, 0x238f, 0x2394; aura_25 0x238d, 0x238e. aura_4/aura_5: nenhum id. Outro id: nada.
  - `0x00aba9e0` (brilho de reforço: maior `id % 100` dos ids acima de `0x1c9eaf4` → tipos 0x1a..0x1e, sprites `+0x2d34`) não tem chamador nem carga de sprite na v322: código morto.
  - **Outros slots (✅ nada no campo):** no objeto do tamer, brinco/colar/anel ficam em `+0x3aec`/`+0x3b58`/`+0x3bc4` (pacote + `0x2438`) e fonte/gema/relógio em `+0x3f30`/`+0x3f9c`/`+0x4008` (pacote + `0x2318`: o objeto pula a região de moedas/buffs; asas `+0x3dec`, conferido pelo `0x00b5bb50`, que copia para `tamer+0x244..0x24c`). Só dois leitores: `0x00b10fb0` soma o campo `+0x90` da tabela de itens de todos os slots equipados (usado num diálogo, `0x0088f770`, limite `0x708`) e `0x00b0e960` (dica da janela de equipamentos). Nenhum entra no vetor de roupa nem na fila do campo.
  - Fonte: na batalha o conjunto dos números de dano vem do byte 1371 do `0x67` (`+0x3735`), não do slot; já implementado (`DamageFonts.g.cs`, ver [batalha](../cliente/batalha.md)).
- **Falta:** trocar velocidade e roupa ao equipar/desequipar — depois das janelas de tamer/inventário (o `0xB1` não traz o traje; vem com o `0x91` e o inventário); ❓ modos de desenho 1/2 dos mapas nas roupas; ❓ caminho montado das luvas. A seleção de personagens continua com o traje padrão (o oficial manda os 11 ids zerados).
- **Sintoma:** o cliente ignora os equipamentos, principalmente os que mudam o campo (ex.: velocidade de movimento).
- **Dados já lidos:** `CharacterDataPacket.PrimaryEquipment` (6 registros de 108 B, offset 100) e `TailEquipment` (23 registros, cauda em 4724; ordem em `CharacterDataPacket.TailOffsets`: 1 Digivice, 13 Dark Card, 14..16 Spirits…). A batalha já lê alguns (`CardSlashCount`).
- **Fazer (RE primeiro):**
  - mapear cada slot (nome, tipo de item, `+0x37xx` no cliente) e quais efeitos de item (`ItemEffect.Code`) o campo usa;
  - velocidade de movimento: achar onde `0x0085e5b0`/`0x008671c0` multiplicam a velocidade pelo efeito do item; conferir contra o servidor (`Movement.Slack`, `EquipmentEffects.xml`) para não gerar `TooFast`;
  - efeitos visuais no tamer/digimon (aura etc.), se o original desenha algo;
  - atualizar ao equipar/desequipar (pacotes de item, ver "Pacotes").

### F4. Seleção de personagens: vitórias e derrotas com o mesmo valor — ✅ corrigido
- **Causa (✅ `0x00b47350`):** o texto `0xef2` recebe vitórias (slot +108), **total − vitórias** (slot +104 menos +108) e a taxa de `0x00b31c00` (`(float)vitórias / (float)total * 100.0f`, `DAT_01006cec` = 100.0f; 0 sem batalhas). O cliente passava o total no lugar das derrotas. O servidor conta certo: fuga e derrota somam só no total (`Battle.End`, `BattleSystem.Finish`). Corrigido em `CharacterSelectScene.Record` (sem limitar: mais vitórias que batalhas dá derrotas negativas, como no original). Testes: `CharacterSelectRecordTests`.

- **Sintoma:** os dois números iguais.
- **Pista:** `CharacterSelectScene.DrawTexts` (linha ~416) formata `TotalWins`, `TotalBattles` e a taxa. Um comentário diz "o original escreve o total de batalhas onde o texto diz Lose".
- **Conferir:**
  - no `0x00b47350`, quais campos do slot entram no `printf` (vitórias, derrotas ou total);
  - no servidor (`CharacterRepository`, `Battle`), se `TotalWins` sobe em fuga/derrota, ou se `TotalBattles` não sobe;
  - nas capturas do oficial (lista de personagens), a relação entre os dois campos.
- Se o original mostra mesmo o total, o bug está no servidor (conta) ou é só o jogador nunca ter perdido: registrar a conclusão.

## Janelas (marco 6 do [cliente novo](cliente-novo.md))

Os botões da HUD já mostram o clique (`FieldHud`), mas não abrem nada. Para cada janela: RE do desenho (posições, sprites, textos `TextAttach`), interação e pacotes, como foi feito nas cenas.

- [ ] **Digimon:** status do digimon (atributos, pontos `0x71`, skills `0x72`), formas (`0x82`), título (`0x97`/`0x99`), troca de líder (`0xF1`) e de posição (`0x173`).
- [ ] **Inventário:** duas bolsas (`0x03`/`0xFC`), mover/pegar (`0x91`), destruir (`0xBD`), organizar (`0x148`), usar (`0x41` → `0xC3` na falha), equipar; cards (`0x90`).
  - [x] Janela 4 desenhada: abas de cards e itens, ícones e contagens, BITs/ladder/medalhas/moedas, slots de card do tamer, botão de organizar com dica e espera de 1 s, dica de item (`Ui/ItemTooltip`, com `Language\Item_Info_US.bin`). Testes: `InventoryWindowTests`, `ItemTooltipTests`.
  - [x] Cursor de itens: pegar da bolsa e dos slots do tamer (`0x00b3ee30`), soltar/equipar com `C2S 0x91` e a resposta `S2C 0x91` (item deslocado vai para o cursor), devolver (mesmo slot, botão direito, recusa), conferência do slot (`0x00b10c90`), item desenhado no lugar da seta. Código: `Features/Inventory/ItemCursor.cs`, `ItemPlaces.cs`, `InventoryHandlers.cs`, `Shared/Packets/Map/ItemMovePackets.cs`. Testes: `ItemCursorTests`, `ItemPlacesTests`, `ItemMovePacketTests`. ❓ chão, depósito, troca, `0x00b2ee10`.
  - [x] Bolsas e tamer atualizados: `0xFC` (bits e bolsas), `0xB1` (`TamerRefreshPacket`; adiado na batalha, mensagens de fama/EXP/nível/classe, registros e boneco vestido de novo), bits da batalha somados. Código: `Features/Tamer/TamerHandlers.cs`, `World/FieldParty.Redress`, `Net/WorldSession.UpdateTamer/UpdateInventory/AddBits`. Testes: `TamerRefreshTests`, `GameSceneTests` (0xB1/0xFC/bits).
  - [x] Organizar (`0x00ae3820` → `C2S 0x148` → `0xFC`), quadro 3 na espera. Código: `BagSorter`. Testes: `BagSorterTests`, `InventoryWindowTests`.
  - [x] Equipar com o botão direito (`0x00b2a130`, parte de equipamentos). Código: `ItemCursor.Equip.cs`, `Button.RightClicked`. Testes: `ItemCursorEquipTests`. ❓ ids especiais, itens de uso, `0x00b2ee10`.
  - [x] Cursor de cards (`0x90` nos dois sentidos, bolsa e slots). Código: `ItemCursor.Cards.cs`, `CardIcons`. Testes: `ItemCursorCardTests`. Servidor: toda recusa do `0x90` responde uid 0.
  - [ ] Usar (duplo clique, `0x41`), dicas de card/medalha/moeda.
  - [x] Servidor: toda recusa do `0x91` responde (`ItemMoveRefusedPacket`, uid 0; também em batalha/transferência, `OnRejected`). Testes: `EquipmentTests`, `InteractionGuardTests`.
- [ ] **Tamer:** dados do tamer (`0x02`/`0x10`), equipamentos (F3), moedas (`0xCB`), vitórias/derrotas (F4).
  - [x] Janela 1 desenhada (`0307873`): retrato, nome, classe e título, nível, fama, recordes, rank com dica, barra e dica de EXP, pet (ícone, nome, HP, barra, cliques que animam o tamer), pontos de equipamento e ícones dos 29 slots. Código: `Features/Tamer/TamerInfoWindow.cs`, `Startup/ItemTable.cs`, `Ui/ItemIcons.cs`, `UiText.DrawOpaque`; pacote: pet e byte 105 do `0x02`. Testes: `TamerInfoWindowTests`, `ItemTableTests`, `MapEntryPacketTests`.
  - [x] Dica de item nos slots (`0x00b266b0` via `0x00b0db10`, no mouse).
  - [x] Pegar/equipar pelo cursor do inventário (`0x00b3ee30`, `0x00b10c90`, `0x00add290`, `0x91`), pontos recalculados na resposta (`0x00b10fb0`).
  - [ ] Janela de títulos (`0x105`), tingimento `0x00b56f00`.

## Pacotes que o servidor implementa e o cliente não trata

Levantado em 2026-12-04 comparando `MapOpcode` usado em `src/DRPG.Server`/`src/DRPG.Shared` com o `MapDecoder` do cliente. Hoje o cliente só decodifica a entrada no mapa, o campo (`0x09`, `0x11`, `0xB0`, `0xC4`), chat, EXP e a batalha; os demais caem em `UnknownPacket`/`IgnoredPacket`.

| Grupo | Opcodes (S2C ou resposta) | Uso no cliente |
|---|---|---|
| Periódicos / estado | `0x10` (resposta ao `0x04`, hoje ignorado), `0xCB` moedas, `0x05`, `0x73`, `0x74`, `0x7E`, `0x7F`, `0x121`, `0x152` (entrada, ignorados por tamanho) | HUD, janela do tamer; identificar os desconhecidos |
| Drops e itens | `0x13` drop no chão, `0x91` pegar/mover, `0xC9` item recebido, `0xC8` item de batalha, `0xFC` inventário, `0xBD` destruir, `0x148` organizar, `0x41`/`0xC3` usar item, `0x85` teleporte por item | inventário, mensagens "item obtido", drops no mapa |
| Digimon | `0xEF` digimon recebido, `0x71` pontos, `0x72` skill, `0x82` formas, `0x97`/`0x99` títulos, `0xF1` líder, `0x173` troca, `0xF0` renomear | janela Digimon, party do campo |
| Cards | `0x90` mover/equipar card | inventário de cards |
| NPCs e lojas | `0x56` escolha de diálogo, `0x50`/`0x51` loja de cards, `0x52`/`0x53` loja de itens | fora deste PR salvo decisão (conversa com NPC) |
| Depósitos e cash | `0x89`/`0x8A`/`0x94` depósito de digimon, `0xCA`/`0xDD`/`0xDE` cash depository, `0x159`/`0x160`/`0x161` cash shop | fora deste PR salvo decisão |

- [ ] Para cada pacote do escopo: layout no `DRPG.Shared` (os do servidor já existem; conferir a leitura nos dois sentidos com golden de `captures.db`), handler no cliente (endereço do caso no despacho S2C: tabela de bytes `0x00acb6a4` → saltos `0x00acb2c4`, índice = opcode − 2), efeito na tela 1:1.
- [ ] Mensagens de sistema que esses pacotes geram (textos `TextAttach`, cores, sons).

## Fora do escopo (salvo decisão do dono)
- Outros jogadores no mapa, conversa com NPC e lojas, depósitos, cash shop, quests (janela).
- Pendências da batalha (ver [batalha no cliente](../cliente/batalha.md#-pendências-após-o-merge-do-pr-53-2026-12-04)).
