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

### F1. NPCs de missão somem depois da batalha e não voltam — ❓ não reproduzido
- **Fase A (2026-12-04):** o servidor não manda `0x09` em lugar nenhum (só existe no `DRPG.Shared`), então os NPCs que o dono vê são os da tabela (`npc_info_us`, col. 9 = 1). O fim de batalha do original (`0x00ab9df0`, `0x00aba0e0` modo 1) não mexe na lista de NPCs, e o cliente novo também não: o teste de cena `GameSceneTests.F1_table_npcs_are_still_on_the_map_after_a_battle` (entra num mapa com um NPC, luta contra o servidor falso, volta) passa com o NPC na mesma área. Falta saber do dono **qual mapa e qual NPC**, se o nome some junto e se o NPC volta ao trocar de mapa, para reproduzir.

- **Sintoma:** os NPCs de missão (os que vêm pelo `S2C 0x09`) somem ao entrar em batalha (esperado) e não reaparecem ao voltar ao campo.
- **Pista:** `FieldState.EnterArea` (`src/DRPG.Client/Features/Field/FieldState.cs`) respawna `QuestNpcs.All` do mapa ao carregar uma área (✅ `0x00ad3730` / `0x00aba410`). Conferir:
  - se a volta da batalha passa por `EnterArea`, ou só restaura a área antiga;
  - se `QuestNpcs` é limpo na entrada da batalha;
  - se o servidor reenvia o `0x09` na volta e o cliente descarta.
- **Referência:** o que o original faz no fim da batalha (`0x00b4e550` caso de saída → `0x00ab9df0`) com a lista de NPCs.

### F2. Forma do digimon no campo não muda depois da evolução em batalha — ✅ corrigido
- **Causa:** no original o parceiro do campo é o próprio objeto que luta como líder (`0x00afb2a0` → `0x00866c30` põe `tamer+0x308` na batalha), então a forma final continua no mapa. O cliente novo carregava o sprite do `FieldParty` só na entrada. Agora `GameScene.ExitBattleMode` copia a espécie final do líder (`BattleState.FinalSpeciesOf`: forma atual ou o bloco ainda guardado) com `FieldParty.ChangePartnerSpecies` (recarrega o `.ani`, parado). Ver [batalha](../cliente/batalha.md#-evolução-em-batalha). Testes: `GameSceneTests.F2_*`.

- **Sintoma:** com aura equipada, o digimon evolui em batalha e continua evoluído, mas no campo aparece na forma rookie.
- **Pista:** a batalha aplica o `0x80`/`0x84` no `BattleCombatant` (forma guardada `+0x528`). O campo desenha o parceiro pela party do `session.Character` (`FieldParty`). Provavelmente o `S2C 0x84` (`0x00afb1b0`) ou o `0x80` não atualizam a party da sessão, ou o seguidor não recarrega o `.ani` da espécie nova.
- **Conferir:** o que o original grava ao fim (`0x007f3a60` aplica a forma; o campo lê de `[DAT_011584f0]` party); se o servidor manda o `0x84` com a espécie certa quando há aura (que mantém a evolução).

### F3. Equipamentos não são carregados nem exibidos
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
- [ ] **Tamer:** dados do tamer (`0x02`/`0x10`), equipamentos (F3), moedas (`0xCB`), vitórias/derrotas (F4).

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
