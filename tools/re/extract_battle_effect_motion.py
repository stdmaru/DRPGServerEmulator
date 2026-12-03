#!/usr/bin/env python3
"""Extracts how each battle effect id moves, animates and is drawn in the v322 client.

The effect manager keeps one record per effect (0x00a1b670): +0 id, +4 direction, +8/+0xc world x/y,
+0x18/+0x1c screen x/y, +0x20 frame, +0x24 end frame, +0x26 step, +0x28 speed, +0x2a alpha, +0x2c sprite,
+0x30 owner. Three jump tables per id: init (0x00a1bf04), update (0x00a9f7ec, every logic step) and draw
(0x00a47e80). This script runs init once and update for a number of steps with tools/re/x86sym.py
(positions as linear expressions of X, Y, the camera, the frame width W and height H, the owner's position),
with two sprite lengths (12 and 20 frames) and directions 3 and 7, then runs draw once, and prints a summary.

Usage:
    tools/re/extract_battle_effect_motion.py <DigimonRPG.bin.orig> [ids...]
"""
import struct
import sys
from collections import defaultdict

sys.path.insert(0, __import__("os").path.dirname(__file__))
from x86sym import Lin, LinMachine, Sym, Unsupported, disassemble, signed  # noqa: E402

INIT, UPDATE, DRAW = 0x00A1BF04, 0x00A9F7EC, 0x00A47E80
INIT_TAIL = 0x00A1BB24
UPDATE_EXITS = {0x00A49B46, 0x00A9F6C2, 0x00A9F7DE}
COUNT = 0x6E8
# record offset -> ebp displacement in 0x00a1b670 (record starts at ebp-0x3c)
REC = -0x3C
OWNER_DELAY, OWNER_DIR = [1], [3]


def load_image(path):
    data = open(path, "rb").read()
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    count = struct.unpack_from("<H", data, pe + 6)[0]
    opt = struct.unpack_from("<H", data, pe + 20)[0]
    base = struct.unpack_from("<I", data, pe + 52)[0]
    table = pe + 24 + opt
    secs = [struct.unpack_from("<8sIIII", data, table + i * 40) for i in range(count)]

    def read(va, n):
        for _, _, vaddr, rsize, rptr in secs:
            if vaddr <= va - base < vaddr + rsize:
                o = rptr + va - base - vaddr
                return data[o:o + n]
        raise Unsupported(f"read {va:#x}")

    return read


class EffectMachine(LinMachine):
    """Reads through the owner, the camera or memory become named Lin terms."""

    def read(self, text):
        try:
            return super().read(text)
        except Unsupported:
            raise

    def deref(self, base, disp):
        if isinstance(base, Sym) and base.name == "G1158530":
            return 1  # option.ini [SPRITE] flags on (defaults)
        if isinstance(base, Sym) and base.name == "GAME":
            return 0  # game manager flags clear
        if isinstance(base, Sym) and base.name in ("MANAGER", "EFFECTS"):
            return 0  # manager flags (exit flags +0x18395/6 ...) start clear
        if isinstance(base, Sym) and base.name == "OWNER":
            owner = {0x168: Lin({"OX": 1}), 0x16C: Lin({"OY": 1}), 0x186: OWNER_DELAY[0], 0x164: OWNER_DIR[0],
                     0x182: 0, 0x188: 0, 0x149: 9}
            if disp in owner:
                return owner[disp]
        return Lin({f"MEM[{base}+{disp:x}]": 1})


def handlers(log, frames=12):
    def const(v):
        return lambda m, a: v

    def ev(kind):
        def h(m, a):
            log.append((kind, a))
            return Sym(f"ret_{kind}", opaque=True)
        return h

    return {
        0x00858E00: const(Lin({"MAP": 1})),
        0x00858DD0: const(Sym("EFFECTS", opaque=True)),
        0x00858DC0: const(Sym("SOUNDS", opaque=True)),
        0x00858DE0: const(Sym("GAME", opaque=True)),
        0x00872680: const(Lin({"W": 1})),
        0x008726B0: const(Lin({"H": 1})),
        0x00AA1F30: ev("erase"),
        0x00A18890: ev("sound"),
        0x00A1B670: ev("spawn"),
        0x00B569F0: ev("draw_alpha"),
        0x00B56FF0: ev("draw_key"),
        0x00F26457: const(0),
        0x00F66ABC: const(0),
        0x00A1B470: const(frames),       # sprite frame count
        0x00A24A60: const(2),            # game mode: battle
    }


ARGS = {0x00A1B470: 0, 0x00A24A60: 0, 0x00858E00: 0, 0x00858DD0: 0, 0x00858DC0: 0, 0x00858DE0: 0, 0x00872680: 2, 0x008726B0: 2, 0x00AA1F30: 2,
        0x00A18890: 2, 0x00A1B670: 8, 0x00B569F0: 11, 0x00B56FF0: 7, 0x00F26457: 0, 0x00F66ABC: 0}


def table(image, va):
    return struct.unpack_from(f"<{COUNT}I", image(va, COUNT * 4))


def simulate(code, nxt, image, eid, init_target, update_target, draw_target, frames, direction, steps=160):
    OWNER_DIR[0] = direction
    log = []
    h = handlers(log, frames)
    # init
    m = EffectMachine(code, nxt, {}, h, this_reg="ecx", image=image, arg_counts=ARGS)
    X, Y = Lin({"X": 1}), Lin({"Y": 1})
    values = {0: eid, 4: direction, 8: X, 0xC: Y, 0x10: -1, 0x14: -1, 0x18: X, 0x1C: Y, 0x20: 0, 0x22: 0, 0x24: frames,
              0x26: 0, 0x28: 2, 0x2A: 0, 0x2C: Sym("SPRITE", opaque=True), 0x30: Sym("OWNER", opaque=True), 0x34: 0}
    for off, v in values.items():
        m.locals[REC + off] = v
    m.regs.update({"ecx": frames, "esi": direction, "eax": -1, "edx": eid - 1, "ebx": Y})
    m.locals[-0x4] = Sym("MANAGER", opaque=True)
    m.run(init_target, lambda a: a == INIT_TAIL)
    record = {off: m.locals.get(REC + off, values[off]) for off in values}
    initial = dict(record)
    # update steps
    timeline = []
    for step in range(steps):
        log.clear()
        u = EffectMachine(code, nxt, record, h, this_reg="ecx", image=image, arg_counts=ARGS)
        u.locals[-0x14] = Sym("THIS", opaque=True)
        u.locals[-0x8] = Sym("MANAGER", opaque=True)
        u.run(update_target, lambda a: a in UPDATE_EXITS)
        erased = any(k == "erase" for k, _ in log)
        spawned = [a for k, a in log if k == "spawn"]
        timeline.append((record.get(0x20), record.get(0x18), record.get(0x1C), record.get(0x2A), erased, spawned,
                         record.get(0x28)))
        if erased:
            break
    # draw once (node = record - 8)
    log.clear()
    d = EffectMachine(code, nxt, {off + 8: v for off, v in record.items()}, h, this_reg="esi", image=image, arg_counts=ARGS)
    try:
        d.run(draw_target, lambda a: False, limit=400)
    except Unsupported:
        pass
    draws = [(k, a) for k, a in log if k.startswith("draw")]
    return initial, timeline, draws


def coef(lin, name):
    return lin.terms.get(name, 0) if isinstance(lin, Lin) else None


def axis_model(value, world, owner, size, cam):
    """(follows_owner, size_halves, k) for x2 = (X|OX) - CAM + halves/2 * size + k, or None."""
    if not isinstance(value, Lin):
        return None
    terms = dict(value.terms)
    follows = owner in terms
    base = owner if follows else world
    if terms.pop(base, 0) != 1:
        return None
    cam_terms = [n for n in terms if n.startswith("MEM[")]
    if len(cam_terms) != 1 or terms.pop(cam_terms[0]) != -1:
        return None
    halves = terms.pop(size, 0) * 2
    if terms or halves.denominator != 1:
        return None
    return follows, int(halves), int(value.k)


def classify(runs):
    """runs[(frames, delay)] = (record, timeline, draws) -> descriptor tuple or None."""
    r12, tl12, d12 = runs[(12, 1)]
    r20, _, _ = runs[(20, 1)]
    r12b, _, _ = runs[(12, 0)]
    def linear(v12, v20):
        if not all(isinstance(v, int) for v in (v12, v20)):
            return None
        a2 = (v20 - v12) * 2 // 8          # in halves of the frame count
        b = v12 - a2 * 12 // 2
        return a2, b
    start = linear(r12[0x20], r20[0x20])
    end = linear(r12[0x24], r20[0x24])
    tl12b = runs[(12, 0)][1]
    speed = tl12[0][6] if tl12 else r12[0x28]
    owner_speed = bool(tl12b) and isinstance(speed, int) and isinstance(tl12b[0][6], int) and speed != tl12b[0][6]
    if not tl12 or start is None or end is None or not isinstance(speed, int):
        return None
    _, x2, y2, alpha, _, _, _ = tl12[0]
    xm = axis_model(x2, "X", "OX", "W", "CAMX")
    ym = axis_model(y2, "Y", "OY", "H", "CAMY")
    if xm is None or ym is None:
        return None
    blend, draw_alpha = 0, 0x20
    if d12:
        kind, args = d12[0]
        if kind == "draw_key":
            blend = 1
        elif len(args) > 5 and isinstance(args[4], int):
            blend = 0 if args[4] == 5 else 2
            draw_alpha = args[5] if isinstance(args[5], int) else 0x20
    # exact when every step keeps the same position formula and the frame advances every speed + 1 steps
    exact = all(row[1] is not None and repr(row[1]) == repr(x2) and repr(row[2]) == repr(y2) for row in tl12)
    frames = [row[0] for row in tl12 if isinstance(row[0], int)]
    per = speed + 1
    expected = [start[1] + start[0] * 6 + (i + 1) // per for i in range(len(frames))]
    exact = exact and frames[:-1] == expected[:len(frames) - 1] and all(row[3] == alpha for row in tl12)
    return (start[0], start[1], end[0], end[1], -1 if owner_speed else speed, int(xm[0] or ym[0]),
            xm[1], xm[2], ym[1], ym[2], blend, draw_alpha, int(exact))


def main():
    path = sys.argv[1]
    image = load_image(path)
    inits, updates, draws_t = table(image, INIT), table(image, UPDATE), table(image, DRAW)
    lo = min(min(inits), min(updates), min(draws_t), INIT_TAIL)
    hi = max(max(inits), max(updates), max(draws_t)) + 0x4000
    code, nxt = disassemble(path, lo, hi)
    ids = [int(x, 16) for x in sys.argv[2:]] or range(1, COUNT + 1)
    rows, failed = [], 0
    for eid in ids:
        for direction in (3, 7):
            runs = {}
            try:
                for frames, delay in ((12, 1), (20, 1), (12, 0)):
                    OWNER_DELAY[0] = delay
                    runs[(frames, delay)] = simulate(code, nxt, image, eid, inits[eid - 1], updates[eid - 1],
                                                     draws_t[eid - 1], frames, direction)
                d = classify(runs)
            except Unsupported:
                d = None
            if d is None:
                failed += 1
                continue
            rows.append((eid, direction) + d)
    print("// <auto-generated> tools/re/extract_battle_effect_motion.py from DigimonRPG.bin.orig (v322), effect manager")
    print("// init 0x00a1bf04, update 0x00a9f7ec, draw 0x00a47e80. </auto-generated>")
    print("namespace DRPG.Client.Features.Battle;")
    print()
    print("public static partial class BattleEffectSprites")
    print("{")
    print("    /// <summary>✅ (id, direction) → motion; ids that do not fit the model are absent (default motion).</summary>")
    print("    private static readonly EffectMotion[] Motions =")
    print("    [")
    for r in rows:
        print("        new(" + ", ".join(str(signed(v, 32)) for v in r) + "),")
    print("    ];")
    print("}")
    print(f"// {len(rows)} rows, {failed} (id, direction) pairs left to the default", file=sys.stderr)


if __name__ == "__main__":
    main()
