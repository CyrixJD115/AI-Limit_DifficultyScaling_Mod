import os
import sys, pickle, bisect, struct, pefile, re
_ROOT = os.path.dirname(os.path.abspath(__file__))
meth, names, data, addrs = pickle.load(open(os.path.join(_ROOT, ".sym.pkl"), "rb"))  # built by il2dis.py
pe = pefile.PE(os.path.join(os.environ.get("AIL_GAME", "/mnt/gamingex/Steam/steamapps/common/AI Limit"), "GameAssembly.dll"), fast_load=True)
img = pe.get_memory_mapped_image()
lo = 0x1000; hi = 0x5d3000 + 0x3bd192c
buf = img[lo:hi]
def resolve(a):
    if a.startswith("0x"): return int(a,16)
    return names[a]
def owner(r):
    i = bisect.bisect_right(addrs, r) - 1
    return meth.get(addrs[i], hex(addrs[i]))
for a in sys.argv[1:]:
    t = resolve(a)
    # include thunks that jmp to t
    targets = {t}
    hits = []
    for op in (b"\xe8", b"\xe9"):
        i = buf.find(op)
        while i != -1:
            rel = struct.unpack_from("<i", buf, i+1)[0]
            dst = lo + i + 5 + rel
            if dst in targets: hits.append((lo+i, op))
            i = buf.find(op, i+1)
    print(f"== xrefs to {meth.get(t, hex(t))} ({t:#x}): {len(hits)}")
    for h, op in hits: print(f"   {h:#x} {'call' if op==b'\\xe8' else 'jmp '} in {owner(h)}")
