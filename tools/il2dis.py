import sys, json, bisect, pickle, os, re
import pefile, capstone
# Paths can be overridden with AIL_DUMP (Il2CppDumper output dir) and AIL_GAME (game dir).
_ROOT = os.path.dirname(os.path.abspath(__file__))
DUMP = os.path.join(os.environ.get("AIL_DUMP", os.path.join(_ROOT, "../../../Dump/GameAssembly_il2cppdump_20261212_0251")), "script.json")
BIN = os.path.join(os.environ.get("AIL_GAME", "/mnt/gamingex/Steam/steamapps/common/AI Limit"), "GameAssembly.dll")
CACHE = os.path.join(_ROOT, ".sym.pkl")
if os.path.exists(CACHE):
    meth, names, data, addrs = pickle.load(open(CACHE, "rb"))
else:
    d = json.load(open(DUMP))
    meth = {}; names = {}
    for m in d["ScriptMethod"]:
        meth.setdefault(m["Address"], m["Name"]); names.setdefault(m["Name"], m["Address"])
    data = {}
    for s in d["ScriptString"]: data[s["Address"]] = 'str "' + s["Value"][:60] + '"'
    for s in d["ScriptMetadata"]: data[s["Address"]] = s["Name"]
    for s in d["ScriptMetadataMethod"]: data[s["Address"]] = s["Name"]
    addrs = sorted(set(d["Addresses"]) | set(meth.keys()))
    pickle.dump((meth, names, data, addrs), open(CACHE, "wb"))
pe = pefile.PE(BIN, fast_load=True)
img = pe.get_memory_mapped_image()
base = pe.OPTIONAL_HEADER.ImageBase
cs = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64); cs.detail = True
def resolve(arg):
    if re.fullmatch(r"0x[0-9a-fA-F]+", arg): return int(arg, 16) - (base if int(arg,16) > base else 0)
    if arg in names: return names[arg]
    c = [n for n in names if n.endswith(arg) or arg in n]
    if len(c) == 1: return names[c[0]]
    print("ambiguous/unknown:", arg, c[:30]); sys.exit(1)
def thunk(t):
    # follow simple jmp thunks
    for ins in cs.disasm(img[t:t+16], base+t):
        if ins.mnemonic == "jmp" and ins.op_str.startswith("0x"): return int(ins.op_str,16)-base
        break
    return None
def name_of(t):
    if t in meth: return meth[t]
    t2 = thunk(t)
    if t2 is not None and t2 in meth: return meth[t2] + " (thunk)"
    return None
for arg in sys.argv[1:]:
    rva = resolve(arg)
    i = bisect.bisect_right(addrs, rva)
    end = addrs[i] if i < len(addrs) else rva + 0x400
    end = min(end, rva + 0x6000)
    print(f"===== {meth.get(rva, '?')} @ RVA {rva:#x} size {end-rva:#x}")
    for ins in cs.disasm(img[rva:end], base + rva):
        note = ""
        if ins.mnemonic.startswith("call") or ins.mnemonic.startswith("j") and ins.op_str.startswith("0x") and not (rva+base <= int(ins.op_str,16) < end+base):
            if ins.op_str.startswith("0x"):
                n = name_of(int(ins.op_str, 16) - base); note = n or ""
        for op in ins.operands:
            if op.type == capstone.x86.X86_OP_MEM and op.mem.base == capstone.x86.X86_REG_RIP:
                tgt = ins.address + ins.size + op.mem.disp - base
                if tgt in data: note = data[tgt]
                elif tgt in meth: note = meth[tgt]
        print(f"  {ins.address-base:8x}: {ins.mnemonic:6} {ins.op_str:45} {('; '+note) if note else ''}")
