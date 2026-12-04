using DRPG.Client.Net;
using DRPG.Client.World;

namespace DRPG.Client.Features.Field;

/// <summary>
/// What the player asks of the field, and the only place of the feature that sends packets (✅ <c>0x00b4c1a0</c> /
/// <c>0x00b4d290</c> / <c>0x00b4b360</c>): a ground click predicts the walk locally (<see cref="FieldState.TryWalkTo"/>) and queues the
/// <c>0x20</c> with the clicked cell, sent at most every 800 ms.
/// </summary>
/// <param name="tamerSpeed">✅ <c>0x00b4d290</c>: the move state of a click (<see cref="TamerSpeed.StateFor"/>); run when null.</param>
public sealed class FieldActions(WorldSession session, FieldState state, Func<MoveState>? tamerSpeed = null)
{

    private readonly MovePacketQueue _moves = new();
    private Cell? _held;

    /// <summary>✅ <c>0x00b4c1a0</c> lines 448-452: Chebyshev distance to engage a wild digimon directly; state 11 = already in battle.</summary>
    public const int BattleRange = 2;
    private const byte WildBattleState = 0x0b;

    /// <summary>True while a <c>0x20</c> waits for the cooldown.</summary>
    public bool HasPendingMove => _moves.HasPending;

    /// <summary>
    /// ✅ <c>0x00b4c1a0</c>: the mouse is pressed or held over <paramref name="target"/>. Clicking a wild digimon within
    /// <see cref="BattleRange"/> cells while standing targets it and sends <c>0x61</c> (<c>0x00ae9210</c>); clicking a farther
    /// wild walks toward it; clicking elsewhere clears the target. Holding on the same cell asks nothing more.
    /// </summary>
    public void PressGround(Cell target, bool freshPress = true)
    {
        if (freshPress)
        {
            var occupant = state.Area.Collision.OccupantAt(target.X, target.Y);
            if (occupant != default && state.Area.Wilds.Find(occupant) is { } wild)
            {
                var tamer = state.Party.Tamer;
                bool inRange = Math.Abs(wild.Entity.Cell.X - tamer.Cell.X) <= BattleRange
                    && Math.Abs(wild.Entity.Cell.Y - tamer.Cell.Y) <= BattleRange;
                if (inRange && (byte)wild.Entity.State != WildBattleState && (byte)tamer.State <= 3)
                {
                    state.SetTargetWild(wild.Serial);
                    session.SendBattleStart(wild.Serial);
                    _held = target;
                    return;
                }
            }
            else
            {
                state.ClearTargetWild();
            }
        }
        if (_held == target)
            return;
        _held = target;
        // ✅ 0x00b4d290: the costume picks run (5) or fast (0x0f); the same state goes in the 0x20
        var moveState = tamerSpeed?.Invoke() ?? MoveState.Run;
        if (state.TryWalkTo(target, moveState))
            _moves.Enqueue(target, moveState);
    }

    /// <summary>The mouse button is up: the next press asks again, even on the same cell.</summary>
    public void ReleaseGround() => _held = null;

    /// <summary>Drops the queued <c>0x20</c> and the held cell (a <c>0xB0</c> placed the tamer somewhere else).</summary>
    public void CancelMoves()
    {
        _moves.Reset();
        _held = null;
    }

    /// <summary>✅ <c>0x00b4b360</c>: sends the queued <c>0x20</c> when its cooldown is over; call every frame.</summary>
    public void Update(ulong nowMs)
    {
        // the cell is inside the map (TryWalkTo), and a map side is at most MapFile.MaxSide: it fits an i16
        if (_moves.TryDequeue(nowMs, out var destination, out var moveState))
            session.SendMove((short)destination.X, (short)destination.Y, (byte)moveState);
    }

    /// <summary>✅ <c>0x00aba410</c>: the loading screen of a map change ended: <c>0x04</c> and <c>0xB0</c>.</summary>
    public void CompleteMapTransition() => session.CompleteMapTransition();
}
