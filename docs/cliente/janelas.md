# Janelas do campo, botões e dicas

UI interativa do campo no cliente novo (PR #51, marco 3, passo 2): botões da barra, dicas, gerenciador de janelas, janela de saída (ESC), janela de opções, minimapa e chat. Desenho da barra em [cena de jogo](cena-jogo.md#ui-do-campo-hud). Regras de coordenadas em [fidelidade e resolução](../arquitetura/resolucao.md) (as posições abaixo são do espaço original 800×600, copiadas do decompilado).

## Botão (`0x009b6fc0`)
- ✅ Estado `+0x20`: 0 normal, 1 mouse em cima, 2 pressionado, 3 desabilitado (`0x009b7660`). Mapa de quadros `+0x28` (padrão 0, 1, 2, 3 por `0x009b7670`); o dono pode reescrever (`0x00b91720` põe 3 ou 0 no estado 0 dos botões de menu).
- ✅ **Controle quente** (`DAT_0135a1e4+4`): o último botão (ou janela, `0x00b641b0`) sob o mouse no quadro (`0x00a17880`). A cena o zera no começo do quadro (`0x00b4e550`). O `WM_LBUTTONDOWN` entrega o "pressionar" **só ao controle quente** (`0x00a17790` → vtable `+8` = `0x009b7460`), e o `WM_LBUTTONUP` também (`0x00a177b0`).
- ✅ Quadro (`0x009b7040`): fora → estado 0; botão solto: pressionado dentro → **clique** (`+0x1e`), estado 2; senão estado 1. Botão segurado: dentro e pressionado dentro → 2; dentro sem ter sido pressionado dentro → **estado não muda**. O callback de clique (vtable `+0x14` = `0x00887cf0`) é um `ret`: o botão não toca som.
- ✅ As dicas só aparecem com o botão quente e o mouse dentro (`0x009b7400`), na hora em que o dono desenha (sem atraso nem fila).
- Código: `Ui/Button.cs`, `Ui/MouseState.cs` (`Hot`).

## Dicas
| Função | Caixa | Texto | Onde |
|---|---|---|---|
| ✅ `0x007de1b0(texto, x, y, w, h, margem, alfa)` (e a versão wide `0x007de3f0`) | `Interface\w_panel.spr` recortado a (texto + 2·margem), misturado a alfa/32 | branco **sem sombra** (`0x00b55760` / `0x00b55a10`) em (x + margem, y + margem) | barras HP/VP/EVP/EXP (margem 3, alfa 0x16), botões de tamanho do chat e botões de menu (alfa 0x10) |
| ✅ `0x007dcfb0(x, y, w, h, 0x20)` | 9 partes `GUI\dr2_in_000_003`, opaca | `0x00b55270` branco com sombra | REWARD, WORLD, SHOP, DEPOSITORY (altura 7 = sem linha do meio) |
| ✅ `0x007dd610(texto, x, y, modo, cor)` | caixa de mensagem de uma linha; modo 1 ou 2: canto em (x, y); outro modo: centrada (x − 14 − w/2, y − 14 − h/2) | centrado na caixa | botões de modo do chat (modo 1), canto 30 px acima |
| ✅ `0x007ddb10(x, y, w, h, alfa)` | `w_panel` recortado | — | nomes no minimapa |

- ✅ **Botões de menu** (`0x00b8e220`, depois dos botões laterais e de teletransporte e antes das abas do chat): botão com estado > 0 (mouse dentro, `+0x20`; não pergunta pelo controle quente) → `0x007de3f0(nome, x, y − 20, 0, 0, 3, 0x10)`. Nomes: textos `0x7db + i` (Tamer Info., Digimon Info., Inventory, Option, Digimon List, Party, Encyclopedia, Group), carregados por `0x00b90570` em `+0x771a0` (wstring a cada 0x18 B, 20 textos `0x7db..0x7ee`); texto vazio não desenha.
- ✅ **Barras** (`0x00b8cf05`…): mouse em `x ≤ mx ≤ x + w`, `y ≤ my ≤ y + h` (`0x00b31aa0`, bordas incluídas, quadro 0) → dica em (x, y − h − 12). HP, VP e EVP medem **o sprite do HP** (`+0x1b0`, `0x00b8d05a`, `0x00b8d16c`); EXP mede o próprio (`+0x2ac`). Textos `"HP %d/%d"`, `"VP %d/%d"`, `"EVP %d/%d"` e `0x885` `"EXP %I64d/%I64d %.2f%%"` com o percentual de `0x00b31c00` (float dos 32 bits baixos). `PrintfFormat` aceita os prefixos `I64`, `l`, `h`.
- ✅ **Botões laterais** (`0x00b8d6aa`): cadeia REWARD → WORLD → SHOP → DEPOSITORY (o primeiro quente). REWARD/SHOP: caixa em (x − w/3 − 10, y − 0x1f/0x1a), largura w + 10, texto em (x − w/3, y − 0x17/0x12); WORLD: caixa (x − 0x32, y − 0x1b, 200), texto (x − 0x28, y − 0x12), com **x e y do botão SHOP** (o teste é no `+0x1d18`, mas a posição vem de `+0x1ce0/+0x1ce4`, `0x00b8d7a1`); DEPOSITORY: caixa (x − 0x1e, y − 0x1a, 300), texto (x − 0x14, y − 0x12). Textos `0x886`, `0x888`, `0x10ee`, `0x887`.
- Código: `Ui/Tooltips.cs`.

## Barra (`0x00b8a850`)
- ✅ Botões de menu (`0x00b91720`; dicas em `0x00b8e220`, ver [dicas](#dicas)): janelas `1, 3, 4, 0xf, 2, 0xcc, 0xa8, 0xb`; o clique fecha/abre a janela (o 1º fecha a 2 antes). Só a **0xf (opções)** existe no cliente; as outras não fazem nada, como uma janela que a fábrica não cria. ❓ A mensagem `0x89e` da 6ª (BATTLE ZONE) e o `+0x20` da janela 0xcc esperam essas janelas.
- ✅ Botões laterais na ordem SHOP (`+0x1cd8`), DEPOSITORY (`+0x773f8`), SEAL (`+0x775e0`), WORLD (`+0x1d18`), depois de REWARD. ❓ Os cliques abrem janelas e mandam pedidos que ainda não existem (`0x00ad57c0`, `0x00ae5f80`, janela `0x1ce`, `+0x180` vtable `+8`): só mostram o pressionar.
- ✅ **Teletransporte** (`0x00b8db44`): `GUI\TeleportEasy_Icon24.spr` quadros 0, 1, 2 fixos (`0x009b71e0`) em (615, 65), (615, 92), (615, 119), só com o minimapa mostrando a imagem e aberto, fora da BATTLE ZONE e dos mapas 0x58, 0x76, 0x78..0x7b. ❓ O clique usa itens (`0x238`, `0x23a..0x23c`).
- Código: `Ui/FieldHud.cs`.

## Gerenciador de janelas (`DAT_01158500`)
- ✅ A fábrica (`0x00b930f0`, chamada por `0x00b9a170` para os ids 0..0x1e5) cria todas as janelas na partida; posição e atalhos de `Window_US.dat` (`0x0078ded0`). Lista na ordem de desenho, a última por cima.
- ✅ **Abrir** (`0x00b9a290`): só se existe, está fechada e o campo não está travado (`+0x3eb0`); vira a de cima (`0x00b99fa0`) e toca `Sound\w_on.wav` (efeito `0xe`), menos o minimapa (5) e a 0x1d. **Fechar** (`0x00b9a120`): vtable `+0x1c` e `Sound\w_off.wav` (`0xf`), menos o minimapa. Os sons da cena são registrados em `0x00b4bab0` (`GameSceneSounds`).
- ✅ **Desenho** (`0x00b9a7c0` → `0x00b641b0`): cada janela visível; a janela sob o mouse vira o controle quente. Com o campo travado, só a janela 6.
- ✅ **Arrastar janela** (`0x00b62700`, `0x00b62710`, `0x00b641b0`): janelas móveis (`Movable`, habilitado em `OptionsWindow`, `0x00b18a30`) trazem a janela para o topo ao clicar, acompanham o mouse mantendo o deslocamento inicial e limitam a posição a `0..800−w` e `0..600−h`, reposicionando seus controles filhos (`OnMoved`).
- ✅ **ESC** (`0x00b4c080`, tecla da cena): nada com o campo travado; senão `0x00b93030` fecha a janela visível mais alta que não esteja na lista (5, 7..10, 0x12, 0x16, 0x21, 0x42, 0x68, 0x3f, 0x123, 0x17b, 0x1ac): manda o ESC para ela (2ª vtable `+4`) e, se ainda visível, chama a vtable `+0x1c` direto (**sem som**). Sem nenhuma, abre a janela 6 com o texto `0xecc`. ❓ Os atalhos de janela (`0x00b9a8d0`) esperam as janelas.
- ❓ Clique no chão bloqueado sob qualquer janela visível (o `0x00b4c1a0` lista janelas uma a uma).
- Código: `Ui/GameWindow.cs`, `Ui/WindowManager.cs`, registro em `GameScene.RegisterWindows` até o gerador de `[Window]` existir.

## Saída, janela 6 (`0x00b80c10`)
- ✅ Vtable `0x01031518`: carga `0x00b81560`, abrir `0x00b814b0`, fechar `0x00b81420`, quadro `0x00b80e80`, tecla `0x00b81450`.
- ✅ Painel `GUI\dr2_sub_007_005.spr` (214×117) centrado: (0x190 − w/2, 0x12c − h/2) = (293, 242). Botões `GUI\dr2_sub_007_001.spr` (45×23): Close (0x34, 0x49), Cancel (0x73, 0x49) e o Cancel da contagem (0x50, 0x49), a partir do canto. Rótulos brancos com sombra em (botão + 8, botão + 6).
- ✅ Pergunta `0xecc` ("Are you sure you want to exit?") centrada (x + w/2 − largura/2) em y + 0x28, cor `0x80ffff`; Close = `0xf1f`, Cancel = `0x516`.
- ✅ **Close**: fecha todas as outras janelas (menos 0xd8), manda o **C2S `0x2B`** (14 B zero; `0x00ae4bf0`; captura: 28 B, resposta S2C `0x2B` vazia), trava o campo (`+0x3eb0 = 1`) e conta **10 s** (`DAT_01011c10`): texto `0xf1c` "Exit after %d second(s)." com `10 − (int)segundos`. No fim, fecha, sai do mundo (`0x00ad0ae0`) e liga `+0x7a4` (`0x00ad0bd0`): o quadro seguinte para a música, fecha as conexões e vai para a **cena 2** (seleção de mundo), não fecha o jogo.
- ✅ **Cancel** (pergunta ou contagem): fecha pela vtable (sem som) e destrava. ❓ O 2º caso abre a janela 0x17b (painéis de missão) e o `0x32` do grupo (`0x00ae2870`) esperam essas features.
- ✅ ESC com a janela aberta a fecha (`0x00b81450`).
- ✅ **Em batalha o ESC não abre a saída** (`0x00b4c080`: só com `+0x80 == 1`, modo campo; em batalha também não fecha janelas). Não dá para sair do jogo no meio da batalha pelo ESC.
- ✅ **Resposta do servidor (S2C `0x2B`, vazio)**: o despachante do mapa (`0xabe26d`) chama `0x00b816e0(1)` na janela 6: liga `+0x690` e passa o Cancel da contagem (`+0x600`) de x + 0x50 para **x + 0x73**. Durante a contagem, com `+0x690`, aparece o botão **"Exit"** (`+0x640`, texto `0xf1e`, rótulo centrado por `0x00b61f50` 6 px abaixo) em (x + 0x34, y + 0x49); o clique fecha a janela, desliga `+0x690` (`0x00b816e0(0)`) e **sai na hora**, pelo mesmo caminho do fim dos 10 s (`0x00b8100a`). Sem a resposta, só a contagem. `+0x690` volta a 0 a cada abertura (`0x00b81560`).
- Código: `Features/Exit/ExitWindow.cs`, `ExitActions.cs`; pacotes `ExitGameRequest` (C2S) e `ExitAllowedPacket` (S2C) no Shared.

## Opções, janela 0xf (`0x00b161b0`)
- ✅ Vtable `0x0102d3f8`: carga `0x00b18540`, abrir `0x00b181c0`, quadro `0x00b16980` + `0x00b18000`. O 4º botão de menu a abre.
- ✅ Fundo `GUI\dr2_sub_001_000(_eng)` (212×486) em ((0x320 − w)/2, (0x258 − h)/2 − 20) = (294, 37); quadro 1 misturado a 0x10. Marca de check `dr2_sub_001_001` (13×13), marca de rádio `dr2_sub_001_002` (8×16); a área de clique de cada caixa é o tamanho da marca.

| Controle | Canto (do da janela) | Opção (`DAT_01158530`) | Efeito |
|---|---|---|---|
| Fechar `dr_friend_002` | (0xbe, 6) | — | fecha pela vtable (sem som) |
| Window Mode | (0x1a, 0x3b), área do rádio | `+0x14` (1 na partida) | `0x00aa4440`: janela ou tela cheia (`IDisplayMode`) |
| Shadow / Translucent / Card Slash | (0x3c, 0x3b / 0x49 / 0x59) | `+2` / `+1` / `+3` | `SpriteOptions` na hora |
| Music 0..4 | (0x46 + 30i, 0x93) | `+8` | 0 para a BGM (`0x00b426e0`); outro: volume `(n − 4)·400` cB (`0x00b42460`), e de 0 volta a tocar (`0x00b42670`) |
| Effect 0..4 | (0x46 + 30i, 0xb3) | `+9` | volume dos efeitos (`0x00a18910`) |
| Refuse Whisper / Party | (0x15 / 0x6e, 0xe9) | `+4` / `+5` | guardado |
| Refuse Fight / Trade | (0x15 / 0x6e, 0xff) | `+6` / `+7` | Trade imprime `0xef7`/`0xef8` no chat (amarelo) |
| View My Item | (0x15, 0x115) | `+0xb` | ❓ manda C2S `0x11b` (`0x00ae50c0`), layout sem captura: só a escolha |
| Simplified 0..2 | (0x1b, 0x150 + 19i) | `+0x10` (`Optimization`) | guardado |
| Idioma 0..1 | (0x7c, 0x195 + 19i) | `+0xc` | ❓ trocar pergunta antes (`0x00b176d0`): só a marca |
| Location Sync `dr2_sub_001_005` | (0xb, 0x196) | — | BATTLE ZONE: `0xef6`; ❓ campo: C2S `0x78` (`0x00ae5b30`) e espera de 5 min "m : ss" em (0x29, 0x1a0) |
| Hot Key (H) `dr2_sub_001_003` | (0xb, 0x1c1) | — | alterna a janela 0x55 (não existe ainda) |
| Exit Game `dr2_sub_001_004` | (0x6f, 0x1c1) | — | abre a janela 6 e fecha as opções |

- ✅ Os botões de baixo são desenhados **antes** de ler o mouse; as caixas e rádios leem e depois desenham a marca.
- ✅ **Gravação**: quando o laço de mensagens termina (`0x00aa4a90` → `0x00aa27e0`), `0x00b429f0` grava no `option.ini`, nesta ordem e com `"%d"` (`0x00b32a00` → `WritePrivateProfileStringA`): `[SPRITE]` alpha, anti, shadow, card, Optimization; `[BGM]` bgm; `[GAME]` whisper, party, pvp, trade; `[BGM]` sound; `[LANGUAGE]` language. Window Mode e View My Item não são gravados. O cliente faz o mesmo ao sair do laço (uma escrita atômica, o resto do arquivo intacto; erro de escrita vai para o log). ❓ O laço também alterna o Window Mode com Alt+F12 fora da batalha: espera o teclado ter essas teclas.
- Código: `Features/Options/OptionsWindow.cs`, `GameOptions.cs` (lido do `option.ini` por `0x00b42be0`), `SoundBank.SetMusicLevel`/`SetEffectLevel`.

## Tamer Info, janela 1 (`0x00b0d380`, desenho implementado em `TamerInfoWindow`)
- ✅ Vtable `0x0102d0fc` (slots como as outras janelas: `+0x18` abrir `0x00b11360`, `+0x1c` fechar `0x00b10c80`, `+0x20` carga `0x00b11480`, `+0x24` mover `0x00b11a60`, `+0x28` quadro `0x00b0ff20`). Objeto de 0xa20 B. 1º botão de menu.
- ✅ **Carga:** fundo `GUI\dr2_sub_000_000` centrado: x = (800 − w)/2, y = (600 − h)/2 − 20. Botões (canto a partir da janela): fechar `+0x44c` (0xf9, 3); barra de EXP `+0x18c` (0x55, 0x53); barra de HP do pet `+0x1cc` (0x97, 0x3c); título `+0x74c` (0xa, 0x8d); pet `+0x40c` (0x97, 0x17); slots de 32×32 (abaixo).
- ✅ **Abrir:** sprites dos botões `dr2_sub_000_002` (HP do pet), `dr2_sub_000_001` (EXP), `dr_friend_002` (fechar), `dr_title_000` (título); recuos fixos dos números `+0x180` = 5, `+0x184` = 15, `+0x188` = 25; recalcula a soma `+0xa1c` (`0x00b10fb0`).
- ✅ **Quadro** (`0x00b0ff20`), nesta ordem: fundo quadro 0 opaco, quadro 1 misturado a 16/32 (`0x00b569f0` modo −1); fechar (clicado → fecha pela vtable, sem som, e não desenha mais nada); retrato `0x00b1ec40(tamer)` **quadro 0** em (0x10, 0x47); nome em (0xf, 0x24) `0x80ffff`; ícone de classe `0x00a14910(+0x12df)` em (0xf, 0x33); título da classe = item `+0x12df` da lista `0x10d1` ("†Rookie Tamer†Bronze Tamer…") em (0x1f, 0x36) branco; nível `+0x12e0` "%d" em (0x76 + 5, 0x63); fama `+0x12e4` "%d" em (0x76 + 5, 0x73); `0x10b8` "(%d Points)" com os pontos ranqueados `+0x12a8` em (0x97, 0x93); `0x10b9` "(Win %d Lose %d)" com `+0x12a4` e `+0x12a6 − +0x12a4` em (0x84, 0xa2); `0x10ba` "%d%% (Win %d Lose %d)" com `(int)taxa`, vitórias `+0x12f8`, batalhas − vitórias (`+0x12fc`) em (0x76 + 25, 0x83); ícone de rank `0x00a14990(+0x12ac)` = `Interface\draw_Tamer_class_Digi.spr` quadro rank − 1 (0 não desenha) em (0x75 + 15, 0x90), com dica (mouse no retângulo de 14×16) nome do rank + `0xefe` ("Digizoid"; nomes de `[DAT_0135a2f8]+0x15e0`, ❓ provavelmente o texto `0xebd` "†Gold †Black †Blue †Red †Brown †Chrome") por `0x007de1b0` em (0x82 + 15, 0x89), margem 5, alfa 32, altura 0x12; barra de EXP `dr2_sub_000_001` em (0x55, 0x53), quadro 0 recortado à largura `(int)((w − 1)·taxa/100 + 1)` (`DAT_01006cec` = 100.0f, `DAT_01006ce8` = 1.0f) com taxa = `0x00b31c00(EXP +0x12e8, próximo +0x12ec)`; dica da barra `0x10bb` "%d/%d %0.f %%" no mouse (−4, −12) branca em fundo opaco `0x733a00`; botão de título (clicado: abre ou fecha a janela de títulos, ❓ id); seção do pet (só com `+0x1dc ≠ 0`); "%d" da soma `+0xa1c` em (0x38, 0xc2); depois `0x00b0e960`, `0x00b0e110`, `0x00b0db10` (slots).
- ✅ Textos por `0x00b55760(fonte, texto, x, y, cor, fundo, transparente)` = `TextOutA` **sem sombra**: com o último argumento 1 o fundo é transparente; com 0 (dicas de EXP e HP) sai um fundo opaco na cor `fundo` (`0x733a00`). Amarelo = `0x80ffff`. Posições somadas ao canto da janela.
- ✅ **Campos do tamer** (`0x00b5bb50`, `+X` = pacote `0x02` Y): `+0x12e0` nível (44), `+0x12e4` fama (48), `+0x12e8` EXP (52), `+0x12ec` próximo (56), `+0x12f0` bits (64), `+0x12f8` vitórias (72), `+0x12fc` batalhas (76), `+0x12a4` vitórias ranqueadas (80), `+0x12a6` batalhas ranqueadas (82), `+0x12a8` pontos (84), `+0x12ac` rank (88), `+0x12b0` ladder (92), `+0x12df` classe (42), `+0x1dc` tipo do pet (4940) e `+0x1e0` HP do pet (4944; ❓ o parser do `0x02` pula esses 8 bytes).
- ✅ **Pet** (`+0x1dc` = 1..5): ícone `0x00b43d20(tipo)` no botão do pet, quadro 2 sem HP, 1 com HP < 1000, 0 senão; barra de HP `dr2_sub_000_002` em (0x97, 0x3c) recortada do mesmo jeito pela taxa HP/5000; nome = item da lista `0x10bc` ("Culumon†Piccolomon†Marin Angemon†DigiGnome†Pitchmon"; tipo 4 → 0, 1 → 1, 2 → 2, 3 → 3, 5 → 4) em (0xc2, 0x1b) amarelo; "HP : %d" em (0xc2, 0x2d) branco; dica da barra "%d/%d (%0.2f%%)" (HP, 5000, taxa). Clicar no pet conta `+0xf698`: no 5º clique o tamer faz a animação 2, no 10º a 3, depois de 12 zera.

### Slots de equipamento (botões 32×32)
| Botão | Canto | Registro (`[DAT_011584f0]+`) | Pacote `0x02` | ItemPlace | Tipo aceito |
|---|---|---|---|---|---|
| `+0x20c` | (0x97, 0xb5) | `0x1344` | primário 0 | 4 | ❓ |
| `+0x24c` | (0xbb, 0xb5) | `0x13b0` | primário 1 | 5 | ❓ |
| `+0x28c` | (0xde, 0xb5) | `0x141c` | primário 2 | 6 | ❓ |
| `+0x2cc` | (0x97, 0xda) | `0x1488` | primário 3 (Digimental 1) | 7 | ❓ |
| `+0x30c` | (0xbb, 0xda) | `0x14f4` | primário 4 | 8 | ❓ |
| `+0x34c` | (0xde, 0xda) | `0x1560` | primário 5 | 9 | ❓ |
| `+0x38c` | (0x97, 0x16b) | `0x36a8` | cauda 0 aura | 0xb | ❓ |
| `+0x3cc` | (0xbb, 0x170) | `0x3714` | cauda 1 digivice | 0xc | ❓ |
| `+0x60c` | (0x3a, 0x142) | `0x3788` | cauda 2 meia | 0xe | ❓ |
| `+0x5cc` | (0x17, 0x142) | `0x37f4` | cauda 3 sapato | 0xf | ❓ |
| `+0x58c` | (0x3a, 0x11f) | `0x3860` | cauda 4 calça | 0x10 | ❓ |
| `+0x54c` | (0x5d, 0x11f) | `0x38cc` | cauda 5 luva | 0x11 | ❓ |
| `+0x50c` | (0x3a, 0xfc) | `0x3938` | cauda 6 camisa | 0x12 | ❓ |
| `+0x4cc` | (0x17, 0xfc) | `0x39a4` | cauda 7 jaqueta | 0x13 | ❓ |
| `+0x48c` | (0x3a, 0xd9) | `0x3a10` | cauda 8 chapéu | 0x14 | ❓ |
| `+0x64c` | (0x60, 0xde) | `0x3a7c` | cauda 9 traje | 0x15 | ❓ |
| `+0x78c` | (0x97, 0xfd) | `0x3ae8` | cauda 10 brinco | 0x16 | ❓ |
| `+0x7cc` | (0xbb, 0xfd) | `0x3b54` | cauda 11 colar | 0x17 | ❓ |
| `+0x80c` | (0xde, 0xfd) | `0x3bc0` | cauda 12 anel | 0x18 | ❓ |
| `+0x9cc` | (0xe1, 0x170) | `0x3c2c` | cauda 13 D-ark card | 0x19 | 37 |
| `+0x84c` | (0x97, 0x121) | `0x3c98` | cauda 14 spirit 1 | 0x1a | 38 |
| `+0x88c` | (0xbb, 0x121) | `0x3d04` | cauda 15 spirit 2 | 0x1b | 38 |
| `+0x8cc` | (0xde, 0x121) | `0x3d70` | cauda 16 spirit 3 | 0x1c | 38 |
| `+0x90c` | (0x17, 0x16e) | `0x3de8` | cauda 17 asas | 0x51 | 40 |
| `+0x94c` | (0x3a, 0x16e) | `0x3e54` | cauda 18 flutuante | 0x52 | 41 |
| `+0x98c` | (0x5d, 0x16e) | `0x3ec0` | cauda 19 emblema | 0x53 | 42 |
| `+0x68c` | (0x10, 0xac) | `0x3f2c` | cauda 20 fonte | 0x54 | 43 |
| `+0x6cc` | (0x97, 0x146) | `0x3f98` | cauda 21 gema | 0x55 | 44 |
| `+0x70c` | (0x17, 0x11f) | `0x4004` | cauda 22 relógio | 0x56 | 45 |

- ✅ Ícone de cada slot com item: `0x00b258c0(x, y do botão, registro, 0, 0, 0, 800, 600)` (roupas em `0x00b0e110`, o resto em `0x00b0e960`).
- ✅ Dica do item com o mouse no slot: `0x00b266b0(mouse x, y, registro, 0, 0)` (`0x00b0db10`).
- ✅ **Clique no slot** (fora de arrastar, sem as janelas 0x16/0x1b, outros estados do cursor `[DAT_011584ec]+0x25d/+0x2cc/+0x25e` livres): com item, em batalha (`+0x80 == 2`) mensagem `0xab5`; no campo `0x00b3ee30(registro, ItemPlace, 0, 0, 0)` **pega o item no cursor** (copia o registro para `[DAT_011584ec]+0x260`; o `0x91` só sai ao soltar no inventário). Com um item no cursor, `0x00b10c90(registro, item, tipo)` confere o tipo e `0x00add290(ItemPlace, 0, 0, 0, 0)` equipa (o item `0x15f93` no D-ark card chama `0x00b3f430`).
- ✅ A soma `+0xa1c` (`0x00b10fb0`) soma o campo `+0x90` do item (`0x00739b40`) de todos os slots (e dos registros `+0x3c9c`, `+0x1348`, `+0x148c` em passos de 0x6c, 3 cada); `0x0088f770` a compara com 1800.
- ❓ Falta: `0x00b10c90` (tipo), a janela de títulos `0x105` e o fechar (`0x00b10c80`). Tabela, ícone e dica estão em [Itens](#itens-tabela-ícone-e-dica-compartilhado-por-tamer-e-inventário).

## Itens: tabela, ícone e dica (compartilhado por tamer e inventário)
- ✅ **`Item_Info`** (`0x00739320` → linha `0x00739f90`, mapa id → registro, busca `0x00739b40`): 33 colunas. Registro: `+0` id (col 0), `+4` nome (1, string), `+0x1c` tipo (2), `+0x20` col 3, `+0x24` descrição (cols 4..12 juntas, cada linha não vazia seguida de `DAT_010d33e8`), `+0x3c` grupo do ícone (13), `+0x40` quadro do ícone (14), `+0x44..+0x60` cols 15..22 (16: 1 000 000; 17 compra; 18 venda), `+0x64/+0x65/+0x66` bytes (23..25), `+0x68` col 26 (duração em segundos nos itens de prazo, ex. 87 400), `+0x6c` col 27, `+0x70` texto do efeito (28, ex. "ATK +24"), `+0x88` col 29, `+0x8c/+0x8d/+0x8e` bytes (30..32). `+0x90` vem de outra tabela (❓ `Item_Equipment_Point`, `0x0073b370`). Na mesma carga: `Make_Item`, `Digimon_Title`, `Item_Equipment_Point`, `MakeItem`, `MakeItem_Material_Item`.
- ✅ **Sprites de ícone** (`0x00b29090`, mapa grupo → sprite, busca `0x00b28f20`): 2 `ni_001`, 3 `ni_002`, 5 `ni_005`, 6 `ni_006`, 7 `ni_007`, 9 `ni_009`, 15..23 `ni_15_1`..`ni_23_1`, 24 `ni_24_1`, 25 `ni_24_2`, 26 `ni_24_3`, 27 `ni_25_1`, 31 `ni_31_1`, 32 `ni_31_2`, 0x62 `BuildupColor`, 0x63 `BuildupCount` (todos `Sprite\*.spr`). Todo grupo usado na `Item_Info` (0, 2..32) tem sprite, menos o 0.
- ✅ **Ícone** (`0x00b258c0(x, y, registro do item, preso, …, recorte 0, 0, 800, 600)`, item id 0 não desenha; linha que a tabela não tem também não): quadro = `+0x40`, sprite do grupo `+0x3c`, por `0x00b57240` no canto (x, y). Casos:
  - byte `+0x69` do registro (byte 105 do `ItemData`, ❓ significado) ≠ 0: o ícone sai misturado (`0x00b569f0`, modo −1);
  - ids `30 010 101..89 999 999` (roupa codificada): `BuildupColor` quadro `(id/100)%100 − 1` (6 se o prazo `+0xc` − agora ≤ 0), o ícone, `BuildupCount` quadro `id%100 − 1`;
  - ids `300 000 000..802 000 000` (❓ `0x11e32dec + 0x1df9b0d8`): `0x00b56f00(…, 0x11)` e `BuildupColor` 7 + `BuildupCount` 9;
  - ids `0x62a..0x62c`: o quadro muda com o tempo que falta (`+0xc` − agora, em faixas de 3600 s);
  - depois, o nome do item cortado por `DAT_0102d8a0` (❓ provavelmente "+"): com 2 partes e número ≠ 0, `BuildupCount` quadro número − 1 por cima.
  - "agora" = `time() − DAT_01158528 + DAT_01158524` (o relógio do servidor guardado no `0x02`).
- ✅ **Idioma** (`Language\Item_Info_US.bin`, `0x007c6b60` → `0x007ca560`): linhas `id|nome|tipo|9 linhas de descrição|efeito` separadas por CR, aplicadas por cima da linha de mesmo id e tipo: nome, descrição (linhas não vazias, cada uma seguida de `\n`) e texto do efeito em inglês. ❓ Campo vazio também substitui.
- ✅ **Colunas usadas pela dica**: 3 raridade (`+0x20`, peça do texto `0x10d6` "†Normal†Rare†Unique†Special†Quest†Event†Set"), 17 preço (`+0x4c`), 20 nível exigido (`+0x58`), 21 classe + 10 (`+0x5c`, peça do `0x10d1`), 23/24 troca/depósito (`+0x64`/`+0x65`), 26 pilha máxima (`+0x68`), 31 conta como 1 (`+0x8d`).

### Dica de item (`0x00b266b0(x, y, registro, preço, cursor)`)
- ✅ Objeto `DAT_0135a1e0`. Sem item ou sem linha na tabela não desenha. O inventário chama com o canto do slot + (0x20, −4) e `param_5 = param_6 = 0`.
- ✅ **Posição**: painel `GUI\dr2_sub_007_015_ENG` (quadro 0). Se `x + w > 800`, `x += 5 − w`; depois `x −= 0x13`; `y −= 0x104` se o resultado for ≥ 0; `y += 9`.
- ✅ **Ordem**: painel; painéis laterais `0x00c73f00`/`0x00c73f30` por efeito do registro (❓ não feitos); nome (`0x00b30ac0`: cabe em 0xfa → centrado em `(x + (0xfa − w)/2, y + 0xb)` branco com sombra; mais largo rola dentro de `(x, y + 0xb)..(x + 0xfa, y + 0x24)` pelo `QueryPerformanceCounter`, ❓ o cliente novo corta); `0x00b30640`: "Exchange / Depository Info" centrado em y + 0x50, "Exchange" (x + 0x25, y + 100), "Depository" (x + 0x88, y + 100), "Conditions of Use" centrado em y + 0x77, "Effect" centrado em y + 0xc0, e `0x00b307a0` "O" verde `0xff00` / "X" vermelho `0xff` em (x + 0x5b, y + 0x65) para troca e (x + 0x5b + 0x72, …) para depósito.
- ✅ **Caixa de texto** `0x007dcad0(x, y + 0xcf, 0xfe, linhas · 14, 0x14)`: `Interface\w_panel` recortado e misturado a 20/32, por cima a moldura de 9 peças `GUI\dr2_in_000_009` com as peças do meio a cada 4 px. Linhas = 2 (+1 material) + efeitos (texto `+0x70` cortado por " / ") + linhas da descrição (cortada por `\n`).
- ✅ **Pontos** (`+0x90` ≥ 1): `0x1137` "EQPT. Points : %d" em (x + 0x3c, y + 0x21) amarelo com sombra.
- ✅ **Quantidade**: pilha `+0x10` ≤ 1000, ou `+0x8d`, ou id da lista fixa (466, 471..490, 1831, 1965, 1981, 1987, 1993, 15005, 16005, 17005, 19005..19019, 21004..21010, 22010, 23154, 23155, 23358..23361, 23521, 2000039..2000044, 2000081, 2000082, 2000120..2000127, 2000130..2000140, 2000146, 2000147): "%d/%d (%s)" com quantidade `+0xc` (1 com `+0x8d` ou id da lista), máximo `+0x68` (1 a partir de 1000) e a raridade, em (x + 0x3d, y + 0x2f) branco com sombra. Senão o item é de prazo: `0xa96` "Remaining Time (%s)" com a raridade no mesmo ponto e `0xa97` "%d day. %d hr. %d min. %d sec." do que falta (`+0xc` − agora, nunca negativo) em (x + 0x3d, y + 0x3c) cor `0x16f7ff`.
- ✅ **Efeitos** (`0x00b25fb0`, cursor começa em y + 0x64): cada peça ocupa `(largura/240 + 1) · 14` px, quebrada por palavra (`DrawText` 0x10) no retângulo de x − 7 a x + 0xe6, preta a partir de cursor + 0x72 e amarela a partir de cursor + 0x71.
- ✅ **Condições**: tipo 5 (menos o id 1000) → `0xa98` "Material Item" em (x + 9, cursor + 0x73), descrição 0x11 mais abaixo; outros tipos → classe `0x10d1[+0x5c − 10]` em (x + 0x2b, y + 0x93) e `0xa99` "Tamer Level %d or higher" em (x + 0x2b, y + 0xa4), laranja sem sombra.
- ✅ **Descrição** (`0x00b25e70`, região `DAT_01158530+0xc` ≤ 1): cada linha em (x + 9, cursor + 0x76 + 14·i) branca com sombra. Por fim o ícone `0x00b258c0` em (x + 0x15, y + 0x24).
- ❓ Preços de loja (`param_5` 1..4: `0xa9a` preço, `0xa9b` medalhas, `0xa9c` moedas, `0xa9d` ladder em (x + 0x3c, y + 0x20) verde), o item no cursor (`param_6`) e a região 2.
- Código: `Ui/ItemTooltip.cs`. Testes: `ItemTooltipTests`.

## Inventário, janela 4 (`0x00b11ee0`, desenho implementado em `InventoryWindow`)
- ✅ **Vtable** `0x0102d1e8`: `+8` `0x00b62700` (arrasta, como as opções), abrir `0x00b13640`, fechar `0x00b133e0`, carga `0x00b13a30`, movida `0x00b13c80`, quadro `0x00b12db0`. Botão de menu 3 (`FieldHud.MenuWindows`).
- ✅ **Carga**: fundo `GUI\dr2_sub_005_000` com o canto inferior direito em (0x29e, 0x1e0). Fechar `dr_friend_002` (0xf9, 6); aba de cards `dr2_sub_005_001` (0xe, 0x1d); aba de itens `dr2_sub_005_002` (0x8a, 0x1d), escolhida de início (`+0x900 = 1`, quadros 3, 3, 3, 3); organizar `Inven_Arrangement_Btn` (0xe1, 5); medalha `Sprite\ni_010` (0xa0, 0xf9); moeda `Sprite\ni_011` (0x3c, 0xf9); bolsa 6 × 4 slots de 34 px nas colunas 24, 63, 102, 141, 0xb4, 0xdb (`0x0102d310`) e linhas 0x3c + 0x22·r; 6 slots de card do tamer de 39 px em (0x10 + 0x27·i, 0x128).
- ✅ **Abrir**: não abre em batalha (`+0x80 == 2`) com `[DAT_011584f4]+4` em 7..9 (❓ não feito); abre junto a janela `0x6a` à direita (❓ não existe ainda) e esconde um campo da `0x50`. A aba escolhida fica entre aberturas.
- ✅ **Quadro**, nesta ordem: fecha sozinha se a cena perdeu o mundo (`+0x772`) ou com as janelas 0x42, 0x26, 0x1c, 0x8e e estados de troca/loja (❓ ainda não existem); fundo quadro 0 + quadro 1 a 16/32; fechar (clicado → fecha pela vtable, sem som); abas (clicada → ela quadros 3, 3, 3, 3, a outra 0..3, página 0 cards / 1 itens); organizar: até 1 s depois de organizar (`scene+0x3f2c`) fica no estado 3 **sem desenhar**; senão desenha, lê o mouse e, com o mouse em cima, dica `0x598` "Bag Auto-Sort" (`w_panel` em (mouse − 3, mouse − 15), largura + 4 × 0x14, alfa 16; texto amarelo com sombra em (mouse, mouse − 10)); clicado → `0x00ae3820` com bolsa 2 (cards) ou 1 (itens) = C2S `0x148` (❓ não enviado: a resposta `0xFC` ainda não é tratada).
- ✅ **Dinheiro**: `0x5a0` "BITs : %s" (`%.f` de `+0x12f0`) e `0x5a1` "LADDER POINT : %s" (`+0x12b0`) por `DrawText` alinhado à direita em (0xe, 0xcf)..(0xfe, 0xdd) e (0xe, 0xed)..(0xfe, 0xfb), laranja `0x4080ff`; `0x5a2` "Medal : %s" (`+0x4070`) em (0xb8, 0xfe) e `0x5a3` "Coin : %s" (`+0x4072`) em (0x54, 0xfe), brancos sem sombra, cada um seguido do seu botão (lê, depois desenha). Números agrupados por `0x00b31150`/`0x00b31080`: vírgula a cada 3 caracteres da direita, o sinal conta ("-123" → "-,123").
- ✅ **Slots de card** (`0x00b124b0`, `tamer+0x15f0`, 6 × 76 B): `Sprite\nc_001` quadro `Card_Info+0x3c` (`0x009b8ac0`; byte 74 do registro ≠ 0 mistura a 7/32, ❓ não lido no pacote); pilha `(short)+0x10` > 1 → "%d" de `(short)+0xe` alinhado à direita em x + 0x1e, y + 2, branco.
- ✅ **Página 0, cards** (`0x00b12580`, `tamer+0x17b8`, 24 × 76 B) e **página 1, itens** (`0x00b128c0`, `tamer+0x1ed8`, 24 × 108 B): ícone no canto do slot; contagem com pilha > 1 ("%d" da quantidade `+0xc`, ou "T" com pilha > 1000) alinhada à direita em x + 0x1f, branca. Item com o campo de conferência errado abre o `MessageBox` de erro e fecha o jogo (o cliente novo recusa o pacote). Mouse em cima, sem item no cursor e sem janela por cima (`0x00b13430`: alguma janela depois desta na lista com retângulo que cruza o do slot) → dica de item em (slot + 0x20, slot − 4). ❓ Dica de card `0x009b7bd0`, cliques (`0x00b29b60` pegar, `0x00b9a770`/`0x00b2a130` duplo clique = usar, `0x00add290` soltar/equipar) e as mensagens de medalhas/moedas acima de 30 000 (`0x5a4`, `0x5a5`).
- ❓ Dicas da medalha e da moeda (`0x00b28830`, `0x00b25050`), cliques nos slots de card (`0x00b137e0`).
- Código: `Features/Inventory/InventoryWindow.cs`, `WindowManager.CoveredAbove`. Testes: `InventoryWindowTests`.

## Minimapa, janela 5
Desenho e tabelas em [cena de jogo](cena-jogo.md#minimapa-windowminimap-janela-5). Conferido no assembly neste PR:
- ✅ Imagens: além da tabela da página, os mapas 0x33..0x35 usam `w_minimap_2` quadro `mapa − 46` (escondidos por `0x00b9cfe0` de qualquer forma); 37..39 → `mapa − 32`.
- ✅ Sem a opção `alpha`, a moldura fica em y + 15 e a imagem é opaca; com ela, y + 20 e a imagem a 0x18.
- ✅ Botão recolher em (0x30d, 5): `dr2_sub_007_022` aberto, `023` recolhido.
- ✅ Marcadores (`0x00b9b930`): NPC na **célula da linha da tabela** (colunas 4, 5), não na do NPC; portal ligado com o quadro 0. Mouse dentro `[x, x + w) × [y, y + h)` → nome. Posição `(int)((float)célula / células · tamanho)`.
- ✅ Nomes (`0x00b9c4b0`): caixa `w_panel` de 17 px, 3 px mais larga que o nome, centrada no mouse e presa à borda direita (x + w ≤ 800), a 0x10; texto branco sem sombra 2 px dentro; um nome por linha, subindo 17 px.
- ❓ Quem abre a janela 5 na entrada não foi lido: o cliente a abre ao entrar no primeiro mapa. ❓ A área de clique é o título e a moldura (o `+0x78` não foi lido). Clique na imagem = andar (`0x00b9d120`, C2S `0xE3`), fora deste PR.
- Código: `Features/Field/MiniMapWindow.cs`; `NpcDefinition.MiniMapFrame`/`OnMiniMap`; `GameData.MapPortals`.

## Chat (abas, modos, tamanho, linhas, rolagem e entrada)
- ✅ Abas (`0x00b91a80`): General e Battle (`+0x4b7b0` = 0/1) usam o quadro 2 quando atuais, 0 senão; Setting usa 2 com a janela 0x10 aberta e o clique a abre; a 3ª ("Watch Battle") **nem lê o mouse nem desenha**. Quadro fixo (sem hover).
- ✅ Modos (`0x00b8fd80`): `000_025` General (0), `000_026` Whisper (1), `000_024` Party (2), `000_027` Shout (3), `000_023` Guild (4); estado 0 com quadro 3, 0 no modo atual. Shout só lê o mouse com GM, classe ≥ 5 ou na BATTLE ZONE; senão desabilitado (`0x009b7660`). Dica `0x88b..0x88f` por `0x007dd610(…, x, y − 30, 1, 0xffffff)`: modo 1, canto da caixa 30 px acima (não centrada).
- ✅ Tamanho (`0x00b8e2a0`): botões normal/max/min (quadros 0, 1, 2 fixos em x 413, 428, 398, y 549); dica `0x890..0x892` 20 px acima; o clique escolhe o tamanho `+0x770a4`: fundo `dr2_main_000_018` em (28, 460) com 81 px, (28, 352) inteiro, (28, 491) com 50 px (`0x00b8f04d`); o topo vale para o clique no chão (`0x00b91ec0`).
- ✅ **Linhas e rolagem** (`0x00b90570` linhas 348–352, `0x00b8e2a0` linhas 50–66, `0x00b33c30`, `0x00b8e6a0` linhas 63–92): lista em `x = 31`, largura `330` px, passo `14` px por linha (`0xe`), branco/cor com sombra: normal `y = 463` (5 linhas, botão subir em `(9, 457)`), máximo `y = 354` (13 linhas, subir `(9, 349)`), mínimo `y = 494` (3 linhas, subir `(9, 488)`), botão descer fixo em `(9, 521)`. Sprites `GUI\dr2_in_000_004.spr`, `GUI\dr2_in_000_005.spr` e trilha `Interface\w_main_chat_wheel.spr`. Roda do mouse sobre a área do chat também rola.
- ✅ **Caixa de entrada e pacotes** (`0x00b90570` linhas 339–341, `0x00b8e6a0` linhas 263–390 & 774, `0x00ad7990`, `0x00aedff0`, `0x00af18c0`): área de clique `(26, 549, 370×19)`, texto em `(32, 551)`, limite de `58` caracteres (`0x3a`). Enter alterna foco e envia **C2S `0x21`** (`SendChatNormalRequest`, 291 B); Escape remove foco sem abrir saída; **S2C `0x21`** (`ChatNormalMessage`, 277 B, branco `245,245,245`), **S2C `0x22`** (`ChatNoticeMessage`, 277 B, ciano `0,255,255`) e **S2C `0x4F`** (`SystemNoticeMessage`, 257 B) alimentam `ChatLog` (capacidade `0x60` linhas).
- ✅ **Balões de fala** (`0x0085e3c0`, `0x0085eb20`, `0x00a10e10`): quando `S2C 0x21`/`0x22` chega para o tamer local no campo, exibe balão com peças 7×7 de `Interface\draw_balloon.spr` (alfa 16/32) em `(x, y − altura − 30)` com ícone de classe + `[nome]` verde (`0xFF00`) e mensagem em `0xCCFFFF` quebrada a 120 px (`0x78`), durando `250` passos (`0xfa`, ~8,3 s) e concatenando novas mensagens até `119` caracteres (`0x77`).
- Código: `Features/Chat/ChatLog.cs`, `ChatHandlers.cs`, `ChatActions.cs`, `Features/Field/SpeechBubble.cs`, `DRPG.Shared/Packets/Map/ChatPackets.cs`, `Ui/FieldHud.cs`.

## Entidade sob o mouse
- ✅ `0x00b4dd90`: com o chão como controle quente, a entidade da grade de ocupação na célula do mouse (`DAT_0135b254`; a célula de cima também é dela). `FieldState.Hovered`.
- ✅ **Placa e barra** (parte do hover da passada `0x00a0d340`, depois da fila e dos portais de cima, `0x00a10aae`): cada entidade da fila cujo serial é o sob o mouse define o texto e o lugar; no fim a passada desenha a placa `0x00a11180` e, só para o **digimon líder do próprio jogador**, a barra de HP `0x00a13e60`. Nada aparece com o mouse fora do chão.

  | Fila | Entidade | Texto | Âncora (x, y) da placa | Modo |
  |---|---|---|---|---|
  | 5 | selvagem | `LV%d %s` (nível `+0x82e`, nome completo da `MonsterRegen`) | (x − w/2 − 7, y − altura) | 2: ícone de grau, amarelo `0xffff` (`+0x2830`) |
  | 2 | digimon do tamer | `LV%d %s` | (x − w/2 − 7, y − altura) | 1: branco `0xffffff` (`+0x282c`) |
  | 3 | tamer | `[%s]` (nome) | classe ≠ 0: (x − 13 − w/2, y − altura); 0: mais 7 px à esquerda | 0: ícone de classe, verde `0xff00`; classe 0 → modo 1 |
  | 6 | NPC (menos os ids `0x2b` e `0x49`) | `[%s]` (nome) | (x − w/2 − 7, y − 100), 50 px mais alto no NPC `0x93` | 1 |

  - ✅ Nome do digimon: o `0x11` traz o nome em 21 bytes; a passada procura na `MonsterRegen` (grupo 19, `CTableClass_RegenInfo`, `0x007b19b0`: id, espécie, nome, …) com `Language\MonsterRegen_US.bin` aplicado (`0x007cbdb0`) a **primeira linha da espécie cujo nome, nos primeiros 20 caracteres, é o do pacote** e mostra o nome inteiro (`Dukemon : Crimson Mo` → `Dukemon : Crimson Mode`). Com `[LANGUAGE] language` > 1 o texto fica vazio (sem placa). ❓ O texto com dono `'%s'의 %s` é montado e sobrescrito logo em seguida pelo `LV%d %s`; os efeitos de título (`+0x940`, `0x00a09580`/`0x00a09200`, `+0x93c == 0xdc` → `0x00a11cd0`) esperam os títulos.
  - ✅ **Altura** `+0x18c` (o quanto a placa fica acima dos pés): digimon `0x007f3bf0(estágio)`, refeito a cada quadro (`0x00a0ece5`): espécie mapeada por `0x007e7470` em {0x35, 0x38, 0x3b, 0x3f, 0x41, 0x4e, 0x63, 0x292} → 65, `0xa0` → 130; senão pelo estágio (byte): 1 → 55, 5 → 130, outro → 85. Tamer 100, ou 140 no tamer 8 (`0x00b5bb50`, `0x00864650`). NPC 100 (`0x0085f0de`).
  - ✅ **Placa** `0x00a11180(x, y, texto, ícone, modo)`: w = largura do texto (+14 com ícone ≠ 0), n = (w + 4) / 7; peças 7×7 de `Interface\draw_balloon.spr` misturadas a 16/32 (modo −1 de `0x00b569f0`): linha de cima em y − 7 (quadros 1, 0 × n, 2), duas linhas de quadro 0 em y e y + 7 (n + 2 peças), linha de baixo em y + 14 (3, 0 × n, 4 recortado a 14 × 7). Ícone de grau `Interface\draw_Monster_class.spr` quadro = grau em (x + 3, y − 1) (`0x00a145d0`); ícone de classe `draw_tamer_class` quadro classe − 1 em (x + 8, y − 1) (`0x00a14910`). Texto sem sombra (`0x00b55760`) em (x + 22, y + 1) com ícone, (x + 8, y + 1) sem. ❓ As linhas de guilda (verde, `w_panel` 18 px) e de título (`+0x250`, ícone `draw_guild_emblem*_S`, cor `0x99ffff`) acima da placa do tamer esperam os pacotes de guilda e título.
  - ✅ **Barra do líder** (`0x00a10249` → `0x00a13e60` com uma linha no campo): `GUI\dr2_sub_007_014.spr` quadro 0 em (x − w/2, y + 10), quadro 1 em (x − w/2, y + 11) recortado a `(int)((w − 1) · pct / 100 + 1)`, `pct = 0x00b31c00(HP +0x8c0, HP máx. +0x8ec)`. Na batalha a mesma função desenha VP e EVP e o percentual.
  - ✅ **Cursor de ataque** (`[DAT_011584ec]+0x25c`, `0x00a0fd4b`..`0x00a0fddb`, `0x00b3e3d0` casos 1..7): ao passar o mouse sobre qualquer digimon (selvagem ou líder), escolhe a classe 1..7 pela diferença `nível − nível do líder` (≥ 10 → 1, 7..9 → 2, 4..6 → 3, −3..3 → 4, −6..−4 → 5, −9..−7 → 6, ≤ −10 → 7) e desenha `Interface\cursor_select.spr` alternando entre os quadros `(classe − 1)·2` e `+1` a cada 6 quadros (200 ms). Célula de portal (`0x00b4e550` linha 606) sobrescreve com `cursor_door` (caso 10).
  - ✅ **Nomes sempre visíveis** (`0x00b37b00`, `0x00b38da0`): nos mapas `0x58` e `0x78..0x7b`, cada NPC visível de `PersonalStore_NPC` com col. 5 (`+0x70`) ≠ 0 desenha a placa `[nome]` no modo 3 (mesmo estilo simples do modo 1). ✅ Os ícones de coleção (`+0x25e` em 1..4, `0x00a0d340` linhas 1296–1328) pertencem ao modo de rede de captura (padrão `0xff` no campo, `0x00b3ebf0`).
  - ✅ **Títulos de digimon e tamer**:
    - Digimon (`digimon_title_us.dat`, `0x00a09580` / `0x00a09200` / `0x00a097e0`): quando o líder possui `TitleId` equipado, desenha `gui\<SpriteFile>` centrado acima de `NameHeight` (com quadro fixo quando col. 15 ≥ 0 ou animado quando `-1`; título `0x276a` deslocado `+0x52` px para baixo com fade nos quadros `0..5` e `55..60`).
    - Tamer (`0x00a11180` linhas 135–242): quando presentes, desenha o título em verde (`0xFF00`) sobre `w_panel` de 18 px em `y − 25`, e acima dele a guilda em ciano (`0x99FFFF`) com emblema `Interface\draw_guild_emblem_S.spr` (ou `draw_guild_emblem2_S.spr` a partir de 1001).
  - Código: `Features/Field/EntityPlates.cs`, `DRPG.Engine/Scenes/CursorView.cs`, `Startup/MonsterRegenTable.cs`, `Startup/NpcTable.cs`, `Startup/DigimonTitleTable.cs`, `SpeciesTables.NameHeight`.
