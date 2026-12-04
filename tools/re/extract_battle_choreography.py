#!/usr/bin/env python3
"""Extracts the per-species battle choreography of the v322 client.

Three functions run every step while a digimon plays its attack (0x007f55d0, state 6), skill 1
(0x007ff330, state 9) or skill 2 (0x0082a030, state 10). They switch on the species (through 0x007e7470)
and, on given frames, start effects (0x00a1b670), play sounds (0x00a18890), fire the impact (0x007f3b00),
or set screen flags. This script runs each function with tools/re/x86sym.py for every species, direction
3 and 7, frames 0..MAX_FRAME and sub-steps 0 and 1 (flags kept between steps, as in the game) and records
what each step does.

Usage:
    tools/re/extract_battle_choreography.py <DigimonRPG.bin.orig> --out src/DRPG.Client/Features/Battle/battle-choreography.bin [--report]
"""
import struct
import sys
from collections import defaultdict

sys.path.insert(0, __import__("os").path.dirname(__file__))
from x86sym import Machine, Sym, Unsupported, disassemble, signed  # noqa: E402

FUNCTIONS = [("Attack", 0x007F55D0, 6), ("Skill1", 0x007FF330, 9), ("Skill2", 0x0082A030, 10)]
REGION = (0x007E7470, 0x00859340)
SPECIES = range(1, int(__import__("os").environ.get("DRPG_SPECIES_END", "0x44D"), 16))
MAX_FRAME = 64
X, Y = Sym("X"), Sym("Y")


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


ARG_COUNTS = {
    0x00858DD0: 0, 0x00858DC0: 0, 0x00858DE0: 0, 0x00858E00: 0, 0x00858DF0: 0, 0x007E7470: 1, 0x00F26457: 0,
    0x00F66ABC: 0, 0x00A1B670: 8, 0x00A18890: 2, 0x007F3B00: 1, 0x00858E30: 1, 0x00858E40: 0, 0x00858E50: 0,
    0x00858E60: 1, 0x00858E90: 1, 0x0085E8E0: 2, 0x007F54C0: 4, 0x00859290: 1, 0x008592C0: 0, 0x008592E0: 2,
}


def handlers(state):
    def const(value):
        return lambda m, args: value

    def event(kind):
        def handle(m, args):
            m.events.append((kind, args))
            return Sym(f"ret_{kind}", opaque=True)
        return handle

    def impact(m, args):
        m.events.append(("impact", args))
        m.fields[0x208] = 8
        return 0

    def base_species(m, args):
        return state["base"](args[0])

    def species_impact(m, args):
        # 0x008592e0(frame, species): 0x00858ea0 gives (impact frame, effect); on that frame it fires the impact
        frame, effect = state["impact_table"](args[1])
        if isinstance(args[0], int) and frame is not None and args[0] == frame:
            impact(m, [effect])
            return 1
        return 0

    def rand(m, args):
        return state["rand"]

    def inline(target, count):
        # Runs a small helper in place (screen dim ramp 0x007f54c0, dim setters 0x00858e30/40/50) so its stores are recorded.
        def handle(m, args):
            sub = Machine(m.code, m.nxt, m.fields, m.handlers, this_reg="ecx", image=m.image, arg_counts=ARG_COUNTS)
            sub.regs["ecx"] = m.regs["ecx"]
            for i, a in enumerate(args[:count]):
                sub.locals[8 + 4 * i] = a
            sub.run(target, lambda a: False)
            m.events.extend(sub.events)
            return sub.regs["eax"]
        return handle

    return {
        0x00858DD0: const(Sym("EFFECTS", opaque=True)),
        0x00858DC0: const(Sym("SOUNDS", opaque=True)),
        0x00858DE0: const(Sym("GAME", opaque=True)),
        0x00858E00: const(Sym("MAP", opaque=True)),
        0x00858DF0: lambda m, args: m.fields[0x814],
        0x007E7470: base_species,
        0x00F26457: const(0),
        0x00F66ABC: rand,
        0x008592E0: species_impact,
        0x00A1B670: event("effect"),
        0x00A18890: event("sound"),
        0x00A18C00: event("sound_obj"),
        0x007F3B00: impact,
        0x00858E30: inline(0x00858E30, 1),
        0x00858E40: inline(0x00858E40, 0),
        0x00858E50: inline(0x00858E50, 0),
        0x00858E60: event("set_4"),
        0x00858E90: event("set_210"),
        0x0085E8E0: event("teleport"),
        0x007F54C0: inline(0x007F54C0, 4),
        0x00859290: event("camera_on"),
        0x008592C0: event("camera_off"),
    }


def timeline_of(code, nxt, image, state, entry, anim, species, direction):
    """Runs one choreography function over every frame and sub-step; returns [(frame, tick, event)]."""
    fields = {0x149: anim, 0x164: direction, 0x814: species, 0x168: X, 0x16C: Y, 0x209: 1,
              0x20A: Sym("HX"), 0x20C: Sym("HY")}
    for i in range(5):
        fields[0x212 + 2 * i], fields[0x21C + 2 * i] = Sym(f"TX{i}"), Sym(f"TY{i}")
    for flag in range(0x1A6, 0x1B1):
        fields[flag] = 0
    timeline = []
    for frame in range(MAX_FRAME):
        for tick in (0, 1):
            fields[0x182], fields[0x188] = frame, tick
            m = Machine(code, nxt, fields, handlers(state), this_reg="ecx", image=image, arg_counts=ARG_COUNTS)
            m.run(entry, lambda a: False)
            timeline.extend((frame, tick, ev) for ev in m.events)
    return normalize(timeline)


# Actions of BattleChoreography.g.cs (ChoreographyAction)
EFFECT, SOUND, IMPACT, MOVE_X, MOVE_Y, DIM_ON, DIM_LEVEL, TELEPORT = range(8)
UNPORTED = defaultdict(int)


def anchor(value):
    """(kind, k): 0 = actor + k, 1..5 = target slot i + k, 6 = fixed k, 7 = home slot + k."""
    if isinstance(value, int):
        return 6, value
    if isinstance(value, Sym) and not value.opaque:
        if value.name in ("X", "Y"):
            return 0, value.k
        if value.name in ("HX", "HY"):
            return 7, value.k
        if value.name[:2] in ("TX", "TY"):
            return 1 + int(value.name[2:]), value.k
    return None


def normalize(timeline):
    """[(frame, tick, raw)] -> sorted [(frame, steps, action, a, b, c, d, e)], steps 1 = first step of the frame, 2 = later, 3 = both."""
    out = defaultdict(int)
    for frame, tick, ev in timeline:
        kind = ev[0]
        row = None
        if kind == "effect":
            eid, _, x, y, d = ev[1][:5]
            ax, ay = anchor(x), anchor(y)
            if ax is None or ay is None or not isinstance(eid, int) or not isinstance(d, int):
                UNPORTED["effect " + repr(ev[1][:5])[:40]] += 1
                continue
            row = (EFFECT, eid, ax[0] * 8 + ay[0], ax[1], ay[1], d)
        elif kind == "sound" and isinstance(ev[1][0], int):
            row = (SOUND, ev[1][0], 0, 0, 0, 0)
        elif kind == "impact" and isinstance(ev[1][0], int):
            row = (IMPACT, ev[1][0], 0, 0, 0, 0)
        elif kind == "field" and ev[1] in (0x168, 0x16C) and anchor(ev[2]) and anchor(ev[2])[0] == 0:
            row = (MOVE_X if ev[1] == 0x168 else MOVE_Y, anchor(ev[2])[1], 0, 0, 0, 0)
        elif kind in ("store", "global") and str(ev[1]).endswith("18394") and isinstance(ev[2], int):
            row = (DIM_ON, ev[2], 0, 0, 0, 0)
        elif kind in ("store", "global") and str(ev[1]).endswith("18397") and isinstance(ev[2], int):
            row = (DIM_LEVEL, ev[2], 0, 0, 0, 0)
        elif kind == "teleport" and anchor(ev[1][0]) and anchor(ev[1][1]):
            ax, ay = anchor(ev[1][0]), anchor(ev[1][1])
            row = (TELEPORT, 0, ax[0] * 8 + ay[0], ax[1], ay[1], 0)
        elif kind == "vcall" or (kind == "field" and ev[1] in (0x208, 0x210)):
            continue
        else:
            UNPORTED[(kind + " " + str(ev[1]))[:40]] += 1
            continue
        out[(frame,) + row] |= 1 if tick == 0 else 2
    return tuple(sorted((key[0], steps) + key[1:] for key, steps in out.items()))


def main():
    path = sys.argv[1]
    report = "--report" in sys.argv
    image = load_image(path)
    code, nxt = disassemble(path, *REGION)
    state = {}

    def base_species(species):
        m = Machine(code, nxt, {}, {}, this_reg="ecx", image=image)
        m.locals[8] = species
        m.regs["esp"] = Sym("esp", opaque=True)
        m.run(0x007E7470, lambda a: False)
        return m.regs["eax"] & 0xFFFF

    state["base"] = base_species

    def impact_table(species):
        m = Machine(code, nxt, {}, {}, this_reg="ecx", image=image)
        m.locals[8], m.locals[0xC], m.locals[0x10] = species, Sym("P1", opaque=True), Sym("P2", opaque=True)
        m.run(0x00858EA0, lambda a: False)
        stores = {ev[1]: ev[2] for ev in m.events if ev[0] == "store"}
        return stores.get("P1+0"), stores.get("P2+0")

    state["impact_table"] = impact_table
    results = {}
    failures = defaultdict(list)
    for name, entry, anim in FUNCTIONS:
        for species in SPECIES:
            for direction in (3, 7):
                variants = []
                try:
                    for roll in (0, 1):
                        state["rand"] = roll
                        variants.append(timeline_of(code, nxt, image, state, entry, anim, species, direction))
                except Unsupported as e:
                    failures[name].append((species, direction, str(e)))
                    continue
                results[(name, species, direction)] = variants
    if "--out" in sys.argv:
        write_table(results, sys.argv[sys.argv.index("--out") + 1])
    if report:
        for name in failures:
            print(name, "failures:", len(failures[name]))
            seen = defaultdict(int)
            for s, d, e in failures[name]:
                seen[e.split(" at ")[0][:60]] += 1
            for k, v in sorted(seen.items(), key=lambda kv: -kv[1])[:15]:
                print("   ", v, k)
        kinds = defaultdict(int)
        random_cases = sum(1 for v in results.values() if v[0] != v[1])
        print("cases", len(results), "random-dependent", random_cases)
        print("distinct timelines", len({t for v in results.values() for t in v}))
        print("events", sum(len(t) for t in {t for v in results.values() for t in v}))
        print("unported", sorted(UNPORTED.items(), key=lambda kv: -kv[1])[:25])
        for v in []:
            for _, _, ev in v[0]:
                kinds[ev[0] if ev[0] != "call" else "call " + ev[1]] += 1
        print(sorted(kinds.items(), key=lambda kv: -kv[1])[:30])
        return


def write_table(results, out_path):
    """Binary table (zlib): magic, timelines (17-byte events), index [function][species - 1][direction 3/7][roll 0/1]."""
    import zlib
    timelines, ids = [], {}
    index = bytearray()
    for name, _, _ in FUNCTIONS:
        for species in range(1, 0x44D):
            for direction in (3, 7):
                variants = results.get((name, species, direction))
                for roll in (0, 1):
                    if variants is None:
                        index += struct.pack("<H", 0xFFFF)
                        continue
                    t = variants[roll]
                    if t not in ids:
                        ids[t] = len(timelines)
                        timelines.append(t)
                    index += struct.pack("<H", ids[t])
    body = bytearray(b"DRPGCHO1")
    body += struct.pack("<H", len(timelines))
    for t in timelines:
        body += struct.pack("<H", len(t))
        for frame, steps, action, a, anchors, c, d, e in t:
            body += struct.pack("<BBBiBiiB", frame, steps, action, signed(a, 32), anchors, signed(c, 32), signed(d, 32),
                                e & 0xFF)
    body += index
    open(out_path, "wb").write(zlib.compress(bytes(body), 9))


if __name__ == "__main__":
    main()
