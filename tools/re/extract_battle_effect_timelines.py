#!/usr/bin/env python3
"""Records, step by step, how each battle effect is drawn in the v322 client (exact timelines).

For each effect id with a sprite (BattleEffectSprites.g.cs) and direction 3 / 7, with the sprite's real frame count read from
resource.hf, it runs the effect manager's init (0x00a1bf04) once and then, every logic step, update (0x00a9f7ec) and draw
(0x00a47e80), with tools/re/x86sym.py, until update erases the effect (0x00aa1f30). Each step keeps what draw did: nothing,
or one call of 0x00b569f0 (mode/alpha) or 0x00b56ff0 (colour key) with the frame and the screen x/y as
base (spawn point or owner) - camera + halves * W/2 (H) + k. A pair is left out when a value is not of that form, when the
owner's frame delay changes more than the pacing, when draw makes more than one call, or when it does not end within 600 steps.

Output: battle-effect-timelines.bin (zlib) for DRPG.Client:
    "DRPGETL1", u32 count; per entry: u16 id, u8 direction, u8 mode (0 one row per step, 1 one row per frame advance, paced by the
    owner's frame delay), u8 first (mode 1: the first row lasts one step more when 1), u16 runs; per run: u8 repeat, i16 frame (-1 = not drawn), u8 blend
    (0 additive, 1 colour key, 2 alpha), u8 alpha, u8 x base (0 spawn point, 1 owner), i8 x halves, i16 x k, u8 y base,
    i8 y halves, i16 y k.

Usage:
    tools/re/extract_battle_effect_timelines.py <DigimonRPG.bin.orig> <resource.hf> <out.bin> [ids...]
"""
import os
import re
import struct
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "..", "..", "tools"))
import extract_battle_effect_motion as M  # noqa: E402
from x86sym import Lin, Unsupported  # noqa: E402

MAX_STEPS = 600
# ✅ 0x00a9f6c2 is not an exit here: for ids >= 0x28a, 0xfe..0x102, 0xe5..0xe7 and 0x244 it advances the frame by the owner's
#    delay (speed +0x28 re-synced to the owner's +0x186, which also sets the step counter +0x26 to it) and erases on the end
#    frame; the other ids go to 0x00a9f7d1 (next effect).
UPDATE_EXITS = {0x00A49B46, 0x00A9F7DE, 0x00A9F7D1}
SPRITES_CS = os.path.join(HERE, "..", "..", "src", "DRPG.Client", "Features", "Battle", "BattleEffectSprites.g.cs")


class Skip(Exception):
    pass


def sprite_paths():
    text = open(SPRITES_CS, encoding="utf-8").read()
    return {int(m.group(1), 16): m.group(2).replace("\\\\", "\\")
            for m in re.finditer(r'\[0x([0-9a-fA-F]+)\] = "([^"]+)"', text)}


def frame_counts(resource_hf, paths):
    import drpg_pack as dp
    _, entries = dp.read_hf(resource_hf)
    by_name = {n.lower(): (o, s) for n, o, s in entries}
    pf = os.path.splitext(resource_hf)[0] + ".pf"
    counts = {}
    with open(pf, "rb") as f:
        for path in set(paths.values()):
            entry = by_name.get(path.lower())
            if entry is None:
                continue
            f.seek(entry[0])
            data = zlib.decompress(f.read(entry[1]))
            counts[path] = struct.unpack_from("<I", data)[0]
    return counts


def axis(value, world, owner, size, cam):
    """(base, halves, k) of base - camera + halves/2 * size + k."""
    if isinstance(value, int):
        raise Skip("constant screen position")
    if not isinstance(value, Lin):
        raise Skip("position")
    terms = dict(value.terms)
    if terms.get(owner, 0) == 1:
        base = 1
        terms.pop(owner)
    elif terms.get(world, 0) == 1:
        base = 0
        terms.pop(world)
    else:
        raise Skip("no anchor")
    cams = [n for n in terms if n.startswith("MEM[")]
    if len(cams) != 1 or terms.pop(cams[0]) != -1:
        raise Skip("camera")
    halves = terms.pop(size, 0) * 2
    if terms or halves.denominator != 1 or value.k.denominator != 1:
        raise Skip("terms")
    return base, int(halves), M.signed(int(value.k) & 0xFFFFFFFF, 32)  # 32-bit arithmetic wraps


def row_of(draws):
    if not draws:
        return (-1, 0, 0, 0, 0, 0, 0, 0, 0)
    if len(draws) > 1:
        raise Skip("several draws")
    kind, args = draws[0]
    frame = args[0]
    if not isinstance(frame, int):
        raise Skip("frame")
    xb, xh, xk = axis(args[2], "X", "OX", "W", "CAMX")
    yb, yh, yk = axis(args[3], "Y", "OY", "H", "CAMY")
    if kind == "draw_key":
        blend, alpha = 1, 0x20
    else:
        if not isinstance(args[4], int):
            raise Skip("mode")
        blend = 0 if args[4] == 5 else 2
        alpha = args[5] if isinstance(args[5], int) else None
        if alpha is None:
            raise Skip("alpha")
    row = (M.signed(frame, 32), blend, alpha & 0xff, xb, xh, xk, yb, yh, yk)
    if not (-0x8000 <= row[0] < 0x8000 and all(-0x80 <= h < 0x80 for h in (xh, yh))
            and all(-0x8000 <= k < 0x8000 for k in (xk, yk))):
        raise Skip("out of range")
    return row


MODE_STEPS, MODE_ADVANCES, MODE_PER_DELAY = 0, 1, 2
# ✅ owner frame delays (+0x186, the .ani frame's first word) recorded: 0..5 hold 99.7 % of the v322 .ani frames
DELAYS = range(6)


def collapse(rows):
    out = []
    for row in rows:
        if out and out[-1][1] == row:
            out[-1][0] += 1
        else:
            out.append([1, row])
    return out


def paced(states, first, d):
    """The steps BattleEffect.Step draws for one row per advance (the update's rule): the step counter starts at -first; every
    step, below the owner's delay d it counts, else the row advances and it restarts at 0; then the row is drawn."""
    rows, tick, i = [], -first, 0
    while True:
        if tick < d:
            tick += 1
        else:
            i, tick = i + 1, 0
        if i >= len(states):
            return rows
        rows.append(states[i])


def by_advance(runs):
    """✅ When the owner's frame delay d only paces the states (each lasts d + 1 steps, the first d + c; with d + c = 0 the
    first is skipped), the timeline is kept per frame advance with c and the client paces it with the owner's current delay;
    checked against paced() for every recorded d."""
    states = [r for _, r in collapse(runs[1])]   # d = 1 draws every state
    first = collapse(runs[1])[0][0] - 1
    if first not in (0, 1):
        return None
    for d, rows in runs.items():
        if paced(states, first, d) != rows:
            return None
    return first, states


def run(code, nxt, image, eid, tables, frames, direction, delay):
    inits, updates, draws_t = tables
    M.OWNER_DIR[0] = direction
    M.OWNER_DELAY[0] = delay
    log = []
    h = M.handlers(log, frames)
    m = M.EffectMachine(code, nxt, {}, h, this_reg="ecx", image=image, arg_counts=M.ARGS)
    X, Y = Lin({"X": 1}), Lin({"Y": 1})
    values = {0: eid, 4: direction, 8: X, 0xC: Y, 0x10: -1, 0x14: -1, 0x18: X, 0x1C: Y, 0x20: 0, 0x22: 0, 0x24: frames,
              0x26: 0, 0x28: 2, 0x2A: 0, 0x2C: M.Sym("SPRITE", opaque=True), 0x30: M.Sym("OWNER", opaque=True), 0x34: 0}
    for off, v in values.items():
        m.locals[M.REC + off] = v
    m.regs.update({"ecx": frames, "esi": direction, "eax": -1, "edx": eid - 1, "ebx": Y})
    m.locals[-0x4] = M.Sym("MANAGER", opaque=True)
    m.run(inits[eid - 1], lambda a: a == M.INIT_TAIL)
    record = {off: m.locals.get(M.REC + off, values[off]) for off in values}
    rows = []
    for _ in range(MAX_STEPS):
        log.clear()
        u = M.EffectMachine(code, nxt, record, h, this_reg="ecx", image=image, arg_counts=M.ARGS)
        u.locals[-0x14] = M.Sym("THIS", opaque=True)
        u.locals[-0x8] = M.Sym("MANAGER", opaque=True)
        u.run(updates[eid - 1], lambda a: a in UPDATE_EXITS)
        if any(k == "erase" for k, _ in log):
            return rows
        log.clear()
        d = M.EffectMachine(code, nxt, {off + 8: v for off, v in record.items()}, h, this_reg="esi", image=image,
                            arg_counts=M.ARGS)
        try:
            d.run(draws_t[eid - 1], lambda a: False, limit=400)
        except Unsupported:
            pass  # past the draw call (as extract_battle_effect_motion.py): the owner checks after it are not followed
        rows.append(row_of([(k, a) for k, a in log if k.startswith("draw")]))
    raise Skip("never ends")


def main():
    binary, resource, out = sys.argv[1:4]
    image = M.load_image(binary)
    tables = (M.table(image, M.INIT), M.table(image, M.UPDATE), M.table(image, M.DRAW))
    lo = min(min(t) for t in tables)
    lo = min(lo, M.INIT_TAIL)
    hi = max(max(t) for t in tables) + 0x4000
    code, nxt = M.disassemble(binary, lo, hi)
    paths = sprite_paths()
    counts = frame_counts(resource, paths)
    ids = [int(x, 16) for x in sys.argv[4:]] or sorted(paths)
    entries, reasons = [], {}
    for eid in ids:
        frames = counts.get(paths.get(eid, ""), 0)
        if frames <= 0:
            reasons["no sprite"] = reasons.get("no sprite", 0) + 2
            continue
        for direction in (3, 7):
            try:
                runs = {d: run(code, nxt, image, eid, tables, frames, direction, d) for d in DELAYS}
                if all(rows == runs[0] for rows in runs.values()):
                    entries.append((eid, direction, MODE_STEPS, 0, runs[0]))
                    reasons["= mode 0 (per step)"] = reasons.get("= mode 0 (per step)", 0) + 1
                elif (advance := by_advance(runs)) is not None:
                    entries.append((eid, direction, MODE_ADVANCES) + advance)
                    reasons["= mode 1 (per advance)"] = reasons.get("= mode 1 (per advance)", 0) + 1
                else:
                    # ✅ 0x00a9f6c2 re-syncs the speed to the owner's delay (and some cases rewrite the speed each step), so
                    #    the steps depend on d in other ways: one per-step timeline per recorded delay
                    for d in DELAYS:
                        entries.append((eid, direction, MODE_PER_DELAY, d, runs[d]))
                    reasons["= mode 2 (per delay)"] = reasons.get("= mode 2 (per delay)", 0) + 1
            except (Skip, Unsupported, KeyError, TypeError, ZeroDivisionError) as e:
                key = type(e).__name__ + f": {str(e)[:60]}"
                reasons[key] = reasons.get(key, 0) + 1
    blob = bytearray(b"DRPGETL1" + struct.pack("<I", len(entries)))
    for eid, direction, mode, first, rows in entries:
        runs = []
        for row in rows:
            if runs and runs[-1][1] == row and runs[-1][0] < 255:
                runs[-1][0] += 1
            else:
                runs.append([1, row])
        blob += struct.pack("<HBBBH", eid, direction, mode, first, len(runs))
        for repeat, (frame, blend, alpha, xb, xh, xk, yb, yh, yk) in runs:
            blob += struct.pack("<BhBBBbhBbh", repeat, frame, blend, alpha, xb, xh, xk, yb, yh, yk)
    with open(out, "wb") as f:
        f.write(zlib.compress(bytes(blob), 9))
    print(f"{len(entries)} timelines, {len(blob)} bytes raw", file=sys.stderr)
    for k, v in sorted(reasons.items(), key=lambda kv: -kv[1]):
        print(f"  {v:5} {k}", file=sys.stderr)


if __name__ == "__main__":
    main()
