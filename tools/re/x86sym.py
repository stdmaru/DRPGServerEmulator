"""A tiny symbolic x86 (32-bit, Intel syntax from objdump) interpreter for the battle choreography extractors.

It runs straight-line case code of the v322 client where `esi` (or `ecx` on entry) is the digimon object:
fields of the object are given concretely (frame, tick, state, direction, species, flags) or symbolically
(world X/Y), globals become named pointers, and calls are recorded as events instead of being executed.
A branch on a value it cannot decide raises Unsupported, so a case is either fully understood or reported.
"""
import re
import subprocess


class Unsupported(Exception):
    pass


class Sym:
    """A symbolic value: name + constant offset (e.g. X + 12), or an opaque name."""

    def __init__(self, name, k=0, opaque=False):
        self.name, self.k, self.opaque = name, k, opaque

    def __add__(self, other):
        if self.opaque:
            return Sym(f"({self})+{other}", opaque=True)
        return Sym(self.name, self.k + other)

    def __repr__(self):
        if self.opaque:
            return self.name
        return self.name if self.k == 0 else f"{self.name}{self.k:+d}"


def disassemble(path, start, stop):
    out = subprocess.run(["objdump", "-d", "-M", "intel", "--no-show-raw-insn",
                          f"--start-address={start:#x}", f"--stop-address={stop:#x}", path],
                         check=True, capture_output=True, text=True).stdout
    code, order = {}, []
    for line in out.splitlines():
        m = re.match(r"\s*([0-9a-f]+):\s+(\S+)(?:\s+(.*))?$", line)
        if m:
            addr = int(m.group(1), 16)
            code[addr] = (m.group(2), (m.group(3) or "").strip())
            order.append(addr)
    nxt = {order[i]: order[i + 1] for i in range(len(order) - 1)}
    return code, nxt


REG32 = ["eax", "ecx", "edx", "ebx", "esp", "ebp", "esi", "edi"]
SUB = {}
for r in "abcd":
    SUB[f"{r}x"] = (f"e{r}x", 0, 16)
    SUB[f"{r}l"] = (f"e{r}x", 0, 8)
    SUB[f"{r}h"] = (f"e{r}x", 8, 8)
for r in ("si", "di", "bp", "sp"):
    SUB[r] = (f"e{r}", 0, 16)
SIZES = {"BYTE": 8, "WORD": 16, "DWORD": 32, "QWORD": 64}


def signed(v, bits):
    v &= (1 << bits) - 1
    return v - (1 << bits) if v >> (bits - 1) else v


class Machine:
    """Runs from an address until `stop(addr)` is true or a `ret` is reached."""

    def __init__(self, code, nxt, fields, handlers, this_reg="esi", image=None, arg_counts=None):
        self.arg_counts = arg_counts or {}
        self.code, self.nxt = code, nxt
        self.image = image                # va -> bytes reader for jump/byte tables
        self.fields = fields              # offset -> int | Sym | None (None = unknown when read)
        self.handlers = handlers          # call target -> fn(machine, args) -> return value
        self.regs = {r: Sym(f"?{r}", opaque=True) for r in REG32}
        self.regs["esi"] = Sym("THIS", opaque=True) if this_reg == "esi" else self.regs["esi"]
        self.regs[this_reg] = Sym("THIS", opaque=True)
        self.locals = {}
        self.pushes = []
        self.events = []
        self.flags = None
        self.reads = set()

    # ---- operands -------------------------------------------------------------------------------------
    def reg_get(self, name):
        if name in self.regs:
            return self.regs[name]
        full, shift, bits = SUB[name]
        v = self.regs[full]
        if isinstance(v, int):
            return (v >> shift) & ((1 << bits) - 1)
        if isinstance(v, Sym) and not v.opaque and shift == 0:
            return v
        return Sym(f"{v}.{name}", opaque=True)

    def reg_set(self, name, value):
        if name in self.regs:
            self.regs[name] = value
            return
        full, shift, bits = SUB[name]
        old = self.regs[full]
        if isinstance(value, int) and isinstance(old, int):
            mask = ((1 << bits) - 1) << shift
            self.regs[full] = (old & ~mask) | ((value << shift) & mask)
        elif isinstance(value, int) and shift == 0:
            self.regs[full] = value  # zero-extended in practice before compares (movzx); good enough here
        else:
            self.regs[full] = value

    def parse_mem(self, text):
        m = re.match(r"(?:(BYTE|WORD|DWORD|QWORD) PTR )?(?:ds:)?\[?([^\]]*)\]?$", text)
        size = SIZES.get(m.group(1) or "DWORD", 32)
        expr = m.group(2)
        if re.fullmatch(r"0x[0-9a-f]+", expr):
            return size, ("abs", int(expr, 16))
        m3 = re.fullmatch(r"(\w+)\*(\d)\+(0x[0-9a-f]+)", expr)
        if m3:
            idx = self.reg_get(m3.group(1))
            if not isinstance(idx, int):
                raise Unsupported(f"table index {idx} in {text}")
            return size, ("abs", int(m3.group(3), 16) + idx * int(m3.group(2)), True)
        m2 = re.fullmatch(r"(\w+)(?:\+(\w+)\*(\d))?([+-]0x[0-9a-f]+)?", expr)
        if not m2:
            raise Unsupported(f"address {text}")
        base, index, scale, disp = m2.groups()
        disp = int(disp, 16) if disp else 0
        if index:
            a, b = self.reg_get(base), self.reg_get(index)
            if isinstance(a, int) and isinstance(b, Sym) and b.name == "THIS":
                a, b, base = b, a, index
            if isinstance(b, int) and isinstance(a, Sym) and a.name == "THIS":
                return size, ("reg", base, disp + b * int(scale))
            raise Unsupported(f"indexed {text}")
        b = self.reg_get(base) if base in self.regs or base in SUB else None
        if isinstance(b, int) and disp >= 0x400000:
            return size, ("abs", b + disp, True)
        return size, ("reg", base, disp)

    def is_mem(self, text):
        return "PTR" in text or text.startswith("ds:") or text.startswith("[")

    def read(self, text):
        text = text.strip()
        if re.fullmatch(r"-?0x[0-9a-f]+|\d+", text):
            return int(text, 16) if "x" in text else int(text)
        if text in self.regs or text in SUB:
            return self.reg_get(text)
        size, loc = self.parse_mem(text)
        if loc[0] == "abs":
            if len(loc) == 3 and self.image is not None:
                return int.from_bytes(self.image(loc[1], size // 8), "little")
            return Sym(f"G{loc[1]:x}", opaque=True)
        _, base, disp = loc
        b = self.reg_get(base)
        if base == "ebp":
            return self.locals.get(disp, Sym(f"local{disp:x}", opaque=True))
        if isinstance(b, Sym) and b.name == "THIS" and disp == 0 and 0 not in self.fields:
            return Sym("VTABLE", opaque=True)
        if isinstance(b, Sym) and b.name == "VTABLE":
            return Sym(f"VCALL{disp:x}", opaque=True)
        if isinstance(b, Sym) and b.name == "THIS":
            self.reads.add(disp)
            v = self.fields.get(disp)
            if v is None:
                return Sym(f"F{disp:x}", opaque=True)
            if isinstance(v, int):
                return v & ((1 << size) - 1) if size < 32 else v
            return v
        return self.deref(b, disp)

    def deref(self, base, disp):
        return Sym(f"[{base}+{disp:x}]", opaque=True)

    def write(self, text, value):
        text = text.strip()
        if text in self.regs or text in SUB:
            self.reg_set(text, value)
            return
        size, loc = self.parse_mem(text)
        if loc[0] == "abs":
            self.events.append(("global", f"{loc[1]:x}", value))
            return
        _, base, disp = loc
        b = self.reg_get(base)
        if base == "ebp":
            self.locals[disp] = value
            return
        if isinstance(b, Sym) and b.name == "THIS":
            self.fields[disp] = value
            if disp not in FLAG_RANGE:
                self.events.append(("field", disp, value))
            return
        self.events.append(("store", f"{b}+{disp:x}", value))

    # ---- execution ------------------------------------------------------------------------------------
    def run(self, start, stop, limit=4000):
        addr = start
        for _ in range(limit):
            if stop(addr):
                return addr
            if addr not in self.code:
                raise Unsupported(f"jump into {addr:#x}")
            op, args = self.code[addr]
            parts = split_args(args)
            nxt = self.nxt.get(addr)
            jump = self.step(addr, op, parts)
            if jump == "ret":
                return None
            addr = jump if jump is not None else nxt
        raise Unsupported(f"too long from {start:#x}")

    def arith(self, a, b, f, name):
        if isinstance(a, int) and isinstance(b, int):
            return signed(f(a, b), 32)
        if name in ("add", "sub") and isinstance(a, Sym) and not a.opaque and isinstance(b, int):
            return a + (b if name == "add" else -b)
        return Sym(f"{name}({a},{b})", opaque=True)

    def step(self, addr, op, parts):
        if op in ("mov", "movzx", "movsx"):
            v = self.read(parts[1])
            if isinstance(v, int) and op == "movsx":
                bits = 16 if "WORD" in parts[1] or parts[1] in ("ax", "cx", "dx", "bx", "si", "di") else 8
                v = signed(v, bits)
            self.write(parts[0], v)
        elif op == "lea":
            size, loc = self.parse_mem(parts[1])
            base = self.reg_get(loc[1]) if loc[0] == "reg" else 0
            self.write(parts[0], self.arith(base, loc[2], lambda x, y: x + y, "add"))
        elif op in ("add", "sub", "and", "or", "xor", "shl", "sar", "shr", "imul"):
            if op == "xor" and parts[0] == parts[1]:
                self.write(parts[0], 0)
            elif op == "imul" and len(parts) == 3:
                self.write(parts[0], self.arith(self.read(parts[1]), self.read(parts[2]), lambda x, y: x * y, "mul"))
            else:
                fns = {"add": lambda x, y: x + y, "sub": lambda x, y: x - y, "and": lambda x, y: x & y,
                       "or": lambda x, y: x | y, "xor": lambda x, y: x ^ y, "shl": lambda x, y: x << y,
                       "sar": lambda x, y: x >> y, "shr": lambda x, y: (x & 0xffffffff) >> y,
                       "imul": lambda x, y: x * y}
                if parts[0] == "esp":
                    return None
                a, b = self.read(parts[0]), self.read(parts[1])
                r = self.arith(a, b, fns[op], op)
                self.write(parts[0], r)
                self.flags = ("test", r, 0, 32)
        elif op in ("inc", "dec"):
            a = self.read(parts[0])
            r = self.arith(a, 1, (lambda x, y: x + y) if op == "inc" else (lambda x, y: x - y), "add" if op == "inc" else "sub")
            self.write(parts[0], r)
            self.flags = ("test", r, 0, 32)
        elif op == "cdq":
            a = self.regs["eax"]
            self.regs["edx"] = (-1 if a < 0 else 0) if isinstance(a, int) else Sym("cdq", opaque=True)
        elif op in ("idiv", "div"):
            d = self.read(parts[0])
            a = self.regs["eax"]
            if isinstance(a, int) and isinstance(d, int) and d:
                q = int(a / d)
                self.regs["eax"], self.regs["edx"] = q, a - q * d
            else:
                self.regs["eax"] = Sym(f"div({a},{d})", opaque=True)
                self.regs["edx"] = Sym(f"mod({a},{d})", opaque=True)
        elif op == "neg":
            a = self.read(parts[0])
            self.write(parts[0], -a if isinstance(a, int) else Sym(f"-({a})", opaque=True))
        elif op == "cmp":
            bits = operand_bits(parts[0])
            self.flags = ("cmp", self.read(parts[0]), self.read(parts[1]), bits)
        elif op == "test":
            bits = operand_bits(parts[0])
            a, b = self.read(parts[0]), self.read(parts[1])
            if parts[0] == parts[1] and isinstance(a, Sym) and a.name in POINTERS:
                a = 0x10000
            self.flags = ("test", self.arith(a, b, lambda x, y: x & y, "and") if parts[0] != parts[1] else a, 0, bits)
        elif op.startswith("j") and op != "jmp":
            if op == "jecxz":
                taken = self.decide("jecxz")
            else:
                taken = self.decide(op)
            if taken:
                return int(parts[0], 16)
        elif op == "jmp":
            if re.fullmatch(r"0x[0-9a-f]+", parts[0]):
                return int(parts[0], 16)
            target = self.read(parts[0])
            if not isinstance(target, int):
                raise Unsupported(f"indirect jmp at {addr:#x}")
            return target
        elif op == "push":
            self.pushes.append(self.read(parts[0]))
        elif op == "pop":
            self.write(parts[0], self.pushes.pop() if self.pushes else Sym("pop", opaque=True))
        elif op == "call":
            target = int(parts[0], 16) if re.fullmatch(r"0x[0-9a-f]+", parts[0]) else None
            if target is None:
                callee = self.read(parts[0])
                if isinstance(callee, Sym) and callee.name.startswith("VCALL"):
                    self.events.append(("vcall", callee.name[5:], []))
                    self.pushes = []
                    self.regs["eax"] = Sym("vret", opaque=True)
                    return None
                raise Unsupported(f"indirect call at {addr:#x}")
            n = self.arg_counts.get(target)
            if n is None:
                args, self.pushes = list(reversed(self.pushes)), []
            else:
                args = list(reversed(self.pushes[len(self.pushes) - n:])) if n else []
                self.pushes = self.pushes[:len(self.pushes) - n]
            handler = self.handlers.get(target)
            if handler is None:
                self.events.append(("call", f"{target:x}", args))
                self.regs["eax"] = Sym(f"ret{target:x}", opaque=True)
            else:
                self.regs["eax"] = handler(self, args)
        elif op.startswith("set"):
            self.write(parts[0], 1 if self.decide("j" + op[3:]) else 0)
        elif op == "ret":
            return "ret"
        elif op in ("nop", "xchg") and (not parts or parts[0] == "ax"):
            pass
        elif op == "nop":
            pass
        else:
            raise Unsupported(f"{op} {parts} at {addr:#x}")
        return None

    def decide(self, op):
        if op == "jecxz":
            v = self.regs["ecx"]
            if not isinstance(v, int):
                raise Unsupported(f"jecxz on {v}")
            return v == 0
        if self.flags is None:
            raise Unsupported(f"{op} without flags")
        kind, a, b, bits = self.flags
        # object pointers are never null
        if isinstance(a, Sym) and a.name in POINTERS:
            a = 0x10000
        if isinstance(b, Sym) and b.name in POINTERS:
            b = 0x10000
        if not isinstance(a, int) or not isinstance(b, int):
            raise Unsupported(f"{op} on {a} vs {b}")
        mask = (1 << bits) - 1
        ua, ub = a & mask, b & mask
        sa, sb = signed(a, bits), signed(b, bits)
        if kind == "cmp":
            r = signed(a - b, bits)
            table = {"je": ua == ub, "jne": ua != ub, "jl": sa < sb, "jle": sa <= sb, "jg": sa > sb, "jge": sa >= sb,
                     "jb": ua < ub, "jbe": ua <= ub, "ja": ua > ub, "jae": ua >= ub, "js": r < 0, "jns": r >= 0}
        else:
            r = sa
            table = {"je": ua == 0, "jne": ua != 0, "js": r < 0, "jns": r >= 0, "jg": r > 0, "jle": r <= 0,
                     "jl": r < 0, "jge": r >= 0}
        if op not in table:
            raise Unsupported(op)
        return table[op]


FLAG_RANGE = range(0x1a6, 0x1b1)
POINTERS = {"THIS", "OWNER", "SPRITE", "MANAGER", "EFFECTS", "SOUNDS", "GAME"}


def split_args(args):
    if not args:
        return []
    out, depth, cur = [], 0, ""
    for ch in args:
        if ch == "[":
            depth += 1
        elif ch == "]":
            depth -= 1
        if ch == "," and depth == 0:
            out.append(cur.strip())
            cur = ""
        else:
            cur += ch
    out.append(cur.strip())
    return out


def operand_bits(text):
    for name, bits in SIZES.items():
        if text.startswith(name):
            return bits
    if text in SUB:
        return SUB[text][2]
    return 32


class Lin:
    """A linear expression: sum(coef * name) + k (names: X, Y, CAMX, W, ...), coefficients may be halves."""

    def __init__(self, terms=None, k=0):
        from fractions import Fraction
        self.terms = {n: Fraction(c) for n, c in (terms or {}).items() if c}
        self.k = k
        self.opaque = False
        self.name = "LIN"

    def plus(self, other, sign=1):
        terms = dict(self.terms)
        if isinstance(other, Lin):
            for n, c in other.terms.items():
                terms[n] = terms.get(n, 0) + sign * c
            return Lin(terms, self.k + sign * other.k)
        return Lin(terms, self.k + sign * other)

    def scaled(self, f):
        from fractions import Fraction
        return Lin({n: c * Fraction(f) for n, c in self.terms.items()}, self.k * f)

    def __add__(self, other):
        return self.plus(other)

    def __repr__(self):
        parts = [f"{c}*{n}" for n, c in sorted(self.terms.items())]
        return "+".join(parts + [str(self.k)])


class LinMachine(Machine):
    """Machine whose symbolic values are Lin (for effect positions): add/sub combine, cdq gives 0, sar 1 halves."""

    def arith(self, a, b, f, name):
        if isinstance(a, int) and isinstance(b, int):
            return signed(f(a, b), 32)
        if name in ("add", "sub"):
            sign = 1 if name == "add" else -1
            if isinstance(a, Lin) and isinstance(b, (Lin, int)):
                return a.plus(b, sign)
            if isinstance(a, int) and isinstance(b, Lin):
                return b.scaled(sign).plus(a)
        if name == "sar" and isinstance(a, Lin) and isinstance(b, int):
            return a.scaled(__import__("fractions").Fraction(1, 2 ** b))
        if name == "imul" and isinstance(a, Lin) and isinstance(b, int):
            return a.scaled(b)
        return Sym(f"{name}({a},{b})", opaque=True)

    def step(self, addr, op, parts):
        if op == "cdq" and isinstance(self.regs["eax"], Lin):
            self.regs["edx"] = 0
            return None
        return super().step(addr, op, parts)
