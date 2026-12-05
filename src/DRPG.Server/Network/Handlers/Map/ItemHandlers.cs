using DRPG.Server.Game;
using DRPG.Server.Game.Economy;
using DRPG.Server.Game.Entities;
using DRPG.Server.Game.Items;
using DRPG.Server.Game.World;
using DRPG.Server.Network.Packets.Map;

namespace DRPG.Server.Network.Handlers;

/// <summary>
/// 0x90 (C2S 186): ✅ mover, equipar, desequipar ou coletar card (<see cref="ItemMoveHeader"/> + registro de 76 B).
/// Places: 1 = chão, 2 = 6 Card Slots equipados (row 0, col 0..5), 3 = mochila de Cards (row 0..3, col 0..5).
/// Confirmado em conn=437, 442, 446: 3→2 (equipar), 2→3 (desequipar), 2→2, 3→3 e 1→3 (coletar).
/// </summary>
[PacketHandler(MapOpcode.CardMove)]
[RequiresState(PlayerStates.Idle)]
public sealed class CardMoveHandler(InteractionGuard guard) : PlayerHandler<CardMoveRequest>
{
    protected override void Handle(Player player, CardMoveRequest request)
    {
        var (header, uid, cardId) = request;
        var cardBag = player.Character.Inventory.Battle;
        var cardSlots = player.Character.Inventory.CardSlots;

        switch (header.From, header.To)
        {
            case (ItemPlace.Ground, ItemPlace.Inventory):
            {
                if (player.Zone is not { } zone || zone.FindDrop(uid) is not { IsCard: true } drop || drop.ItemId != cardId
                    || !guard.CanPickUp(player, drop))
                {
                    Refuse(player, header);
                    return;
                }
                if (cardBag.Add(drop.ItemId, 1) is not [.., var card])
                {
                    Refuse(player, header);
                    return;
                }
                zone.RemoveDrop(drop);
                player.Character.Economy.RecordItems(Pickup(drop), [(drop.ItemId, 1)], cards: true);
                player.RequestImmediateSave();
                player.Send(new CardMovePacket(header with { ToA = card.Row, ToB = card.Column }, card));
                break;
            }
            case (ItemPlace.Inventory, ItemPlace.Inventory):
                MoveCard(player, header, uid, cardId, cardBag, ItemMoveHandler.SlotOf(header.FromA, header.FromB),
                    cardBag, ItemMoveHandler.SlotOf(header.ToA, header.ToB));
                break;
            case (ItemPlace.Inventory, ItemPlace.CardSlots):
                MoveCard(player, header, uid, cardId, cardBag, ItemMoveHandler.SlotOf(header.FromA, header.FromB),
                    cardSlots, CardSlotOf(header.ToA, header.ToB));
                break;
            case (ItemPlace.CardSlots, ItemPlace.Inventory):
                MoveCard(player, header, uid, cardId, cardSlots, CardSlotOf(header.FromA, header.FromB),
                    cardBag, ItemMoveHandler.SlotOf(header.ToA, header.ToB));
                break;
            case (ItemPlace.CardSlots, ItemPlace.CardSlots):
                MoveCard(player, header, uid, cardId, cardSlots, CardSlotOf(header.FromA, header.FromB),
                    cardSlots, CardSlotOf(header.ToA, header.ToB));
                break;
            default:
                Refuse(player, header);
                break;
        }
    }

    /// <summary>✅ Em batalha ou numa transferência o cliente também espera a resposta (<c>scene+0xcd3</c>).</summary>
    protected override void OnRejected(Player player, CardMoveRequest request) => Refuse(player, request.Header);

    private static void Refuse(Player player, ItemMoveHeader header) => player.Send(new CardMoveRefusedPacket(header));

    private static void MoveCard(Player player, ItemMoveHeader header, uint uid, uint cardId,
        Bag fromBag, int fromSlot, Bag toBag, int toSlot)
    {
        if (fromSlot < 0 || toSlot < 0 || fromBag[fromSlot] is not { } card || card.Uid != uid || card.ItemId != cardId
            || !fromBag.MoveTo(fromSlot, toBag, toSlot, out var displaced))
        {
            Refuse(player, header);
            return;
        }
        player.MarkDirty();
        player.Send(new CardMovePacket(header, card, displaced));
    }

    internal static EconomyReason Pickup(ItemDrop drop) =>
        new(EconomySource.DropPickup, "pickup", $"drop {drop.Uid} dono {drop.OwnerCharacterUid}");

    internal static int CardSlotOf(int row, int column) =>
        row == 0 && column is >= 0 and < Inventory.CardSlotCount ? column : -1;
}

/// <summary>
/// 0x91 (C2S 250): ✅ mover item (<see cref="ItemMoveHeader"/> + registro do item). Do chão: origem (y, x) e destino
/// "qualquer lugar"; o oficial tira o item do chão (0x13 zerado com x, y) e responde com a posição usada. Dentro do
/// inventário: linha e coluna de origem e destino, trocando se o destino está ocupado. A coleta passa pelo
/// <see cref="InteractionGuard.CanPickUp"/> (distância e janela do dono).
/// </summary>
[PacketHandler(MapOpcode.ItemDropGet)]
[RequiresState(PlayerStates.Idle)]
public sealed class ItemMoveHandler(InteractionGuard guard) : PlayerHandler<ItemMoveRequest>
{
    protected override void Handle(Player player, ItemMoveRequest request)
    {
        var (header, uid, itemId) = request;
        var bag = player.Character.Inventory.Main;
        long now = player.Character.Inventory.Clock.UnixNow;
        var equipment = player.Character.Inventory.Equipment;

        if (header.From == ItemPlace.Ground && header.To == ItemPlace.Inventory)
        {
            if (player.Zone is not { } zone || zone.FindDrop(uid) is not { IsCard: false } drop || drop.ItemId != itemId
                || !guard.CanPickUp(player, drop))
            {
                Refuse(player, header);
                return;
            }
            if (bag.Add(drop.ItemId, 1) is not [.., var item])            // inventário cheio: fica no chão
            {
                Refuse(player, header);
                return;
            }
            zone.RemoveDrop(drop);
            player.Character.Economy.RecordItems(CardMoveHandler.Pickup(drop), [(drop.ItemId, 1)], cards: false);
            player.RequestImmediateSave();
            player.Send(new ItemMovePacket(header with { ToA = item.Row, ToB = item.Column }, item));
            return;
        }

        if (header.From == ItemPlace.Inventory && header.To == ItemPlace.Inventory)
        {
            int from = SlotOf(header.FromA, header.FromB), to = SlotOf(header.ToA, header.ToB);
            if (bag[from] is not { } item || item.Uid != uid || item.ItemId != itemId || item.IsExpired(now)
                || !bag.Move(from, to, out var displaced))
            {
                Refuse(player, header);
                return;
            }
            player.MarkDirty();
            player.Send(new ItemMovePacket(header, item, displaced));
            return;
        }

        // ✅ Equipar item: Inventário (3) → Slot de equipamento (4..9, 11, 12, 14..28, 81..86)
        if (header.From == ItemPlace.Inventory && EquipmentSlots.IsEquipmentPlace(header.To))
        {
            int fromSlot = SlotOf(header.FromA, header.FromB);
            if (header.ToA != 0 || header.ToB != 0 || bag[fromSlot] is not { } item || item.Uid != uid || item.ItemId != itemId)
            {
                Refuse(player, header);
                return;
            }
            if (!EquipmentSlots.CanEquip(header.To, item, player.Character.Level, now))
            {
                Refuse(player, header, LevelOrTime(item, player.Character.Level, now));
                return;
            }
            if (!bag.MoveTo(fromSlot, equipment, (int)header.To, out var displaced))
            {
                Refuse(player, header);
                return;
            }
            ApplyEquipmentChange(player, header, item, displaced);
            return;
        }

        // ✅ Desequipar item: Slot de equipamento → Inventário (3)
        if (EquipmentSlots.IsEquipmentPlace(header.From) && header.To == ItemPlace.Inventory)
        {
            int toSlot = SlotOf(header.ToA, header.ToB);
            if (header.FromA != 0 || header.FromB != 0 || toSlot < 0
                || equipment[(int)header.From] is not { } item || item.Uid != uid || item.ItemId != itemId)
            {
                Refuse(player, header);
                return;
            }

            // Se o slot de destino no inventário já está ocupado, só permite troca se o item deslocado puder ir para o slot de equipamento
            if (bag[toSlot] is { } existing && !EquipmentSlots.CanEquip(header.From, existing, player.Character.Level, now))
            {
                Refuse(player, header, LevelOrTime(existing, player.Character.Level, now));
                return;
            }
            if (!equipment.MoveTo((int)header.From, bag, toSlot, out var displaced))
            {
                Refuse(player, header);
                return;
            }
            ApplyEquipmentChange(player, header, item, displaced);
            return;
        }

        // ✅ Mover/trocar entre dois slots de equipamento compatíveis (ex.: Crest 1 ↔ Crest 2, Digimental 1 ↔ 3)
        if (EquipmentSlots.IsEquipmentPlace(header.From) && EquipmentSlots.IsEquipmentPlace(header.To))
        {
            if (header.From == header.To || header.FromA != 0 || header.FromB != 0 || header.ToA != 0 || header.ToB != 0
                || equipment[(int)header.From] is not { } item || item.Uid != uid || item.ItemId != itemId)
            {
                Refuse(player, header);
                return;
            }
            if (!EquipmentSlots.CanEquip(header.To, item, player.Character.Level, now))
            {
                Refuse(player, header, LevelOrTime(item, player.Character.Level, now));
                return;
            }
            if (equipment[(int)header.To] is { } existing && !EquipmentSlots.CanEquip(header.From, existing, player.Character.Level, now))
            {
                Refuse(player, header, LevelOrTime(existing, player.Character.Level, now));
                return;
            }
            if (!equipment.Move((int)header.From, (int)header.To, out var displaced))
            {
                Refuse(player, header);
                return;
            }
            ApplyEquipmentChange(player, header, item, displaced);
            return;
        }

        Refuse(player, header);                                          // lugar que o servidor não move
    }

    /// <summary>Fora do estado (em batalha, numa troca…) o pedido também é recusado com resposta, sem mexer em nada.</summary>
    protected override void OnRejected(Player player, ItemMoveRequest request) => Refuse(player, request.Header);

    /// <summary>
    /// ✅ Toda recusa responde: sem o <c>0x91</c> o cliente fica esperando (<c>scene+0xcd4</c>) e não solta nem devolve mais nada.
    /// </summary>
    private static void Refuse(Player player, ItemMoveHeader header, InventoryItem? reason = null) =>
        player.Send(new ItemMoveRefusedPacket(header, reason));

    /// <summary>O item, quando a recusa é pelo nível ou pelo prazo dele (o cliente diz o motivo pelo registro); senão null.</summary>
    private static InventoryItem? LevelOrTime(InventoryItem item, ushort tamerLevel, long now) =>
        item.IsExpired(now) || item.Info is { Level: > 1 } info && tamerLevel < info.Level ? item : null;


    private static void ApplyEquipmentChange(Player player, ItemMoveHeader header, InventoryItem moved, InventoryItem? displaced)
    {
        EquipmentService.Changed(player);
        player.Send(new ItemMovePacket(header, moved, displaced));
    }

    internal static int SlotOf(int row, int column) =>
        row is >= 0 and < Inventory.Size / Inventory.Columns && column is >= 0 and < Inventory.Columns
            ? row * Inventory.Columns + column : -1;
}

/// <summary>0xBD (C2S 254): ✅ cabeçalho (inventário → chão, linha e coluna) + registro: o item é destruído.</summary>
[PacketHandler(MapOpcode.ItemDestroy)]
[RequiresState(PlayerStates.Idle)]
public sealed class ItemDestroyHandler : PlayerHandler<ItemDestroyRequest>
{
    protected override void Handle(Player player, ItemDestroyRequest request)
    {
        var (header, uid) = request;
        if (header.From != ItemPlace.Inventory) return;
        var bag = player.Character.Inventory.Main;
        int slot = ItemMoveHandler.SlotOf(header.FromA, header.FromB);
        if (bag[slot] is not { } item || item.Uid != uid) return;
        bag.Destroy(slot);
        player.RequestImmediateSave();
        player.Send(new ItemDestroyPacket(header, item));
    }
}

/// <summary>
/// 0x148 (C2S 38): ✅ botão de auto-organizar inventário (DigimonRPG.bin @ 0x00B1310F / 0x00B13355 / 0x00AE3820).
/// Layout: u32 action (0), u32 0, u16 bagType (1 = inventário principal [aba 1, +0x1ED8], 2 = bolsa de batalha
/// [aba 0, +0x17B8]; 3/4 = warehouse). Ignorado em batalha; junta pilhas parciais, ordena os itens e devolve 0xFC.
/// </summary>
[PacketHandler(MapOpcode.InventorySort)]
[RequiresState(PlayerStates.Idle)]
public sealed class InventorySortHandler : PlayerHandler<InventorySortRequest>
{
    public const ushort MainInventoryType = 1;
    public const ushort BattleBagType = 2;

    protected override void Handle(Player player, InventorySortRequest request)
    {
        if (request.Action != 0) return;

        BagKind? bagKind = request.BagType switch
        {
            MainInventoryType => BagKind.Inventory,
            BattleBagType => BagKind.Battle,
            _ => null,
        };
        if (bagKind is null) return;

        player.Character.Inventory.BagOf(bagKind.Value).Sort();
        player.MarkDirty();
        player.Send(new InventoryRefreshPacket(player.Character));
    }
}

/// <summary>
/// 0x41 (C2S 822): ✅ usar item. u32 3, registro do item (uid em +0), bloco do digimon alvo (selvagem: uid 0 e o
/// serial dele em +4). Regras em <see cref="ItemUseService.UseOnTarget"/>. Em batalha, 0xC3.
/// </summary>
[PacketHandler(MapOpcode.ItemUse)]
[RequiresState(PlayerStates.Idle)]
public sealed class ItemUseHandler(ItemUseService items) : PlayerHandler<ItemUseRequest>
{
    protected override void Handle(Player player, ItemUseRequest request) =>
        items.UseOnTarget(player, request.ItemUid, request.Target);

    protected override void OnRejected(Player player, ItemUseRequest request) => player.Send(new ItemUseFailedPacket());
}

/// <summary>
/// 0x85 (C2S 138): ✅ usar item numa posição do mapa (Teleport 900 / Teleport X 907).
/// Layout: i32 X, i32 Y, u32 place (3), ItemRecord (108 B), 18 zeros (conn=125/234/469).
/// Resposta oficial: 0x10 (broadcast na zona) → 0x85 (124 B) → 0xC9 (604 B com quantidade atualizada).
/// </summary>
[PacketHandler(MapOpcode.ItemTeleport)]
[RequiresState(PlayerStates.Idle)]
public sealed class ItemTeleportHandler(ItemUseService items) : PlayerHandler<ItemTeleportRequest>
{
    protected override void Handle(Player player, ItemTeleportRequest request)
    {
        var (x, y, place, uid, itemId) = request;
        items.UseAtPosition(player, place, uid, itemId, x, y);
    }
}
