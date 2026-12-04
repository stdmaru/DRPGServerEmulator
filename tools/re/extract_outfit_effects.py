#!/usr/bin/env python3
"""Extracts the wing, floating-effect and emblem draws of the v322 paper doll (0x0099fb90) as data.

Each draw function of an outfit slot is a long chain of item-id cases, every case a fixed list of
FUN_00b569f0 / FUN_00b56ff0 calls (frame, effect sprite, x + dx, y + dy, blend mode, alpha). The
script runs every function symbolically (x86sym) once per wing (item type 40), floating effect (41)
and emblem (42) of item_info_us, records the calls and writes one line per draw. It also extracts
the effect sprite table (0x00a24a80) and the sprites whose frame count wraps each item's counter
(0x009a77c0 emblem, 0x009a8510 floating, 0x009a7fe0 wings).

Usage (from work/):
  python3 -I server/tools/re/extract_outfit_effects.py client/DigimonRPG.bin.orig client/table.hf \\
      --pack tools > server/src/DRPG.Client/Data/outfit-effects.txt
"""
import argparse
import difflib
import importlib.util
import os
import re
import struct
import subprocess
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import x86sym as X  # noqa: E402

SPRITES = (0x00A24A80, 0x00A25E00)
# name -> (start, stop, slot of the item that selects the case)
LAYERS = {
    'EmblemBack': (0x009A25E0, 0x009A3FD0, 10),
    'FloatBack': (0x009A4CA0, 0x009A4DB0, 9),
    'WingsBack': (0x009A0010, 0x009A0F60, 8),
    'EmblemFront': (0x009A3FD0, 0x009A4CA0, 10),
    'FloatFront': (0x009A4DB0, 0x009A6B00, 9),
    'WingsFront': (0x009A0F60, 0x009A1FF0, 8),
}
OLD_WINGS = (0x009A1FF0, 0x009A25E0)
WRAPS = {'E': (0x009A77C0, 0x009A7FE0, 10), 'W': (0x009A7FE0, 0x009A8510, 8), 'F': (0x009A8510, 0x009A8CE0, 9)}
COUNTERS = {0x2B06C: 'E', 0x2B070: 'F', 0x2B078: 'W'}
DPAD = range(0x25C9, 0x25CD)          # 0x0099fb90 passes the body frame as their emblem frame
TYPES = {40: 8, 41: 9, 42: 10}
ARGC = {0xA24A80: 1, 0xB569F0: 11, 0xB56FF0: 7, 0x86D220: 1, 0x86D200: 1, 0xB1EBB0: 1}


class Image:
    def __init__(self, path):
        self.data = open(path, 'rb').read()
        pe = struct.unpack_from('<I', self.data, 0x3C)[0]
        count = struct.unpack_from('<H', self.data, pe + 6)[0]
        opt = struct.unpack_from('<H', self.data, pe + 20)[0]
        self.base = struct.unpack_from('<I', self.data, pe + 52)[0]
        self.sections = []
        for i in range(count):
            o = pe + 24 + opt + 40 * i
            size, va, _, raw = struct.unpack_from('<IIII', self.data, o + 8)
            self.sections.append((va, size, raw))

    def offset(self, address):
        rva = address - self.base
        for va, size, raw in self.sections:
            if va <= rva < va + size:
                return rva - va + raw
        raise ValueError(hex(address))

    def read(self, address, n):
        o = self.offset(address)
        return self.data[o:o + n]

    def cstring(self, address):
        o = self.offset(address)
        return self.data[o:self.data.index(b'\0', o)].decode('latin1')


def s32(v):
    v &= 0xFFFFFFFF
    return v - (1 << 32) if v >> 31 else v


class Doll(X.LinMachine):
    """Outfit vector and effect sprites as symbols; a sprite's frame count (+4) reads as `frames`."""

    def __init__(self, *a, outfit, frames=10_000, **k):
        super().__init__(*a, **k)
        self.outfit, self.frames, self.counter = outfit, frames, None
        self.wraps = []

    def deref(self, base, disp):
        if isinstance(base, X.Sym) and base.name == 'OUTFIT':
            return self.outfit[disp // 4]
        if isinstance(base, X.Sym) and base.name.startswith('SPR'):
            self.wraps.append(int(base.name[3:]))
            return self.frames
        if isinstance(base, X.Sym) and base.name == 'COUNTER':
            return self.counter
        return super().deref(base, disp)

    def write(self, text, value):
        size, loc = (None, None) if not self.is_mem(text.strip()) else self.parse_mem(text.strip())
        if loc and loc[0] == 'reg' and isinstance(self.reg_get(loc[1]), X.Sym) and self.reg_get(loc[1]).name == 'COUNTER':
            self.counter = value
            return
        super().write(text, value)

    def decide(self, op):
        kind, a, b, bits = self.flags
        nonnull = lambda v: 0x10000 if isinstance(v, X.Sym) and v.name.startswith('SPR') else v  # noqa: E731
        self.flags = (kind, nonnull(a), nonnull(b), bits)
        return super().decide(op)


def machine(image, start, stop, outfit, args, extra=None):
    code, nxt = X.disassemble(image.path, start, stop)
    handlers = {0xA24A80: lambda m, a: X.Sym(f'SPR{a[0]}', opaque=True),
                0xB569F0: lambda m, a: m.events.append(('blend', a)) or 0,
                0xB56FF0: lambda m, a: m.events.append(('plain', a)) or 0}
    handlers.update(extra or {})
    m = Doll(code, nxt, {}, handlers, this_reg='ecx', image=image.read, arg_counts=ARGC, outfit=outfit)
    m.locals = dict(args)
    first = min(code)
    return m, nxt[nxt[first]]          # past push ebp / mov ebp,esp: the arguments are m.locals[8..]


def draws(m):
    out = []
    for kind, a in m.events:
        if kind not in ('blend', 'plain'):
            continue
        frame = a[0]
        if isinstance(frame, X.Sym):
            frame = COUNTERS.get(int(frame.name[1:], 16), None) if frame.name.startswith('F2b') else 'B'
            if frame is None:
                raise X.Unsupported(f'frame {a[0]}')
        sprite = int(a[1].name[3:])
        dx, dy = (s32(v.k) for v in (a[2], a[3]))
        mode, alpha = (s32(a[4]), a[5]) if kind == 'blend' else ('plain', 32)
        out.append((frame, sprite, dx, dy, mode, alpha))
    return out


def run_layer(image, layer, outfit):
    start, stop, _ = LAYERS[layer]
    m, entry = machine(image, start, stop, outfit, {8: X.Sym('TAMER', opaque=True), 0xC: X.Lin({'X': 1}),
                                                     0x10: X.Lin({'Y': 1}), 0x14: X.Sym('OUTFIT', opaque=True), 0x18: -1})
    m.run(entry, lambda a: False, limit=50_000)
    return draws(m)


def run_old_wings(image, outfit, direction, pass_):
    extra = {0x86D220: lambda m, a: X.Lin({'AY': 1}), 0x86D200: lambda m, a: X.Lin({'AX': 1}),
             0xB1EBB0: lambda m, a: X.Sym('SPRANI', opaque=True)}
    m, entry = machine(image, *OLD_WINGS, outfit, {8: X.Sym('TAMER', opaque=True), 0xC: X.Lin({'X': 1}),
                                                    0x10: X.Lin({'Y': 1}), 0x14: X.Sym('BODYFRAME', opaque=True),
                                                    0x18: X.Sym('OUTFIT', opaque=True), 0x1C: direction,
                                                    0x20: X.Sym('P7', opaque=True), 0x24: pass_}, extra)
    m.run(entry, lambda a: False, limit=50_000)
    return m


def run_wrap(image, counter, outfit, value):
    start, stop, _ = WRAPS[counter]
    m, entry = machine(image, start, stop, outfit, {8: X.Sym('COUNTER', opaque=True), 0xC: X.Sym('OUTFIT', opaque=True)})
    m.counter = value
    m.run(entry, lambda a: False, limit=50_000)
    return m


def sprite_table(image):
    """✅ 0x00a24a80: `cmp esi, N; ja; jmp [esi*4+table]`, each case `push OFFSET path` (68 imm32)."""
    out = subprocess.run(['objdump', '-d', '-M', 'intel', '--no-show-raw-insn', f'--start-address={SPRITES[0]:#x}',
                          f'--stop-address={SPRITES[0] + 0xc0:#x}', image.path], check=True, capture_output=True, text=True).stdout
    m = re.search(r'cmp\s+esi,(0x[0-9a-f]+)\s*\n.*\n.*jmp\s+DWORD PTR \[esi\*4\+(0x[0-9a-f]+)\]', out)
    count, table = int(m.group(1), 16) + 1, int(m.group(2), 16)
    default = None
    result = {}
    for case in range(count):
        target = struct.unpack('<I', image.read(table + 4 * case, 4))[0]
        code = image.read(target, 5)
        if code[0] != 0x68:
            default = default or target
            continue
        result[case] = image.cstring(struct.unpack('<I', code[1:])[0])
    return result


def items(pack_dir, hf):
    spec = importlib.util.spec_from_file_location('drpg_pack', os.path.join(pack_dir, 'drpg_pack.py'))
    pack = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(pack)
    _, entries = pack.read_hf(hf)
    with open(hf[:-3] + '.pf', 'rb') as pf:
        for name, off, ln in entries:
            if name.lower() != 'table\\item_info_us.dat':
                continue
            pf.seek(off)
            plain = zlib.decompress(pack.old_decode(zlib.decompress(pf.read(ln))))
            count, p, found = struct.unpack_from('<I', plain, 0)[0], 4, {8: [], 9: [], 10: []}
            for _ in range(count):
                n = struct.unpack_from('<I', plain, p)[0]
                row = plain[p + 4:p + 4 + 2 * n].decode('utf-16le').split('|')
                p += 4 + 2 * n
                if len(row) > 2 and row[2].isdigit() and int(row[2]) in TYPES:
                    found[TYPES[int(row[2])]].append(int(row[0]))
            return found
    raise SystemExit('item_info_us.dat not found')


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('binary')
    ap.add_argument('table_hf')
    ap.add_argument('--pack', required=True, help='folder with drpg_pack.py (work/tools)')
    a = ap.parse_args()
    image = Image(a.binary)
    image.path = a.binary
    by_slot = items(a.pack, a.table_hf)
    print('# v322 wings, floating effects and emblems of the paper doll (0x0099fb90).')
    print('# Generated by tools/re/extract_outfit_effects.py: do not edit.')
    print('# sprite <index> <path>                      effect sprite of 0x00a24a80')
    print('# draw <layer> <item> <frame> <sprite> <dx> <dy> <mode> <alpha> [alone]')
    print('#   frame: E/F/W the emblem/floating/wings counter, B the body frame, or a number;')
    print('#   dx, dy from the entity point; alone: only without an emblem and without wings')
    print('# oldwing <item> <pass> <direction> <sprite> <mode> <alpha>   by the body frame, at the body corner')
    print('# wrap <E|F|W> <item> <sprite>...           the counter goes back to 0 at each sprite\'s frame count')
    for index, path in sorted(sprite_table(image).items()):
        print(f'sprite {index} {path}')

    def emit(layer, item, ops, alone=()):
        for i, (frame, sprite, dx, dy, mode, alpha) in enumerate(ops):
            if layer.startswith('Emblem') and item in DPAD and frame == 'E':
                frame = 'B'
            print(f'draw {layer} {item} {frame} {sprite} {dx} {dy} {mode} {alpha}{" alone" if i in alone else ""}')

    for layer, (_, _, slot) in LAYERS.items():
        for item in by_slot[slot]:
            outfit = [0] * 11
            outfit[slot] = item
            ops = run_layer(image, layer, outfit)
            alone = ()
            if layer == 'FloatFront':
                # ✅ 0x009a4db0: some floating effects draw a part only with no emblem and no wings
                other = run_layer(image, layer, outfit[:8] + [1] + outfit[9:])
                matcher = difflib.SequenceMatcher(a=ops, b=other, autojunk=False)
                kept = {i for blk in matcher.get_matching_blocks() for i in range(blk.a, blk.a + blk.size)}
                alone = set(range(len(ops))) - kept
                if len(kept) != len(other):
                    raise SystemExit(f'FloatFront {item}: wings change more than a conditional part')
            emit(layer, item, ops, alone)
    # ✅ 0x009a25e0 and 0x009a1ff0 (pass 0) also draw some floating effects behind the tamer, first
    for item in by_slot[9]:
        with_emblem = run_layer(image, 'EmblemBack', [0] * 9 + [item, 1])
        emit('FloatBehindEmblem', item, with_emblem)
        o = [0] * 11
        o[8], o[9] = 1, item
        behind = draws(run_old_wings(image, o, 0, 0))
        emit('FloatBehindWings', item, behind)
    for item in by_slot[8]:
        for pass_ in (0, 1):
            for direction in range(8):
                o = [0] * 11
                o[8] = item
                for frame, sprite, dx, dy, mode, alpha in draws(run_old_wings(image, o, direction, pass_)):
                    if frame != 'B' or (dx, dy) != (0, 0):
                        raise SystemExit(f'old wing {item}: unexpected draw')
                    print(f'oldwing {item} {pass_} {direction} {sprite} {mode} {alpha}')
    for counter, (_, _, slot) in WRAPS.items():
        for item in by_slot[slot]:
            o = [0] * 11
            o[slot] = item
            m = run_wrap(image, counter, o, 20_000)
            if m.wraps:
                print(f'wrap {counter} {item} ' + ' '.join(str(s) for s in m.wraps))
            elif m.counter != 20_000:
                raise SystemExit(f'wrap {counter} {item}: reset without a sprite')


if __name__ == '__main__':
    main()
