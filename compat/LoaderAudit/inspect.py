import sys, struct, hashlib, bisect
import pefile, capstone
p=sys.argv[1]
data=open(p,'rb').read()
pe=pefile.PE(data=data)
base=pe.OPTIONAL_HEADER.ImageBase
print('SHA256',hashlib.sha256(data).hexdigest(), 'length',len(data),'imagebase',hex(base))
text=next(s for s in pe.sections if s.Name.startswith(b'.text'))
raw=text.get_data(); start=base+text.VirtualAddress
print('text',hex(start),len(raw))
targets={}
for word in (b'[svr2011] attire count:',b'[svr2011] superstar mods: {}: {} attires',b'SVR2011_TEST_ATTIRE_LOG'):
    pos=0
    while (pos:=data.find(word,pos))!=-1:
        try:
            va=base+pe.get_rva_from_offset(pos)
            targets[va]=word.decode();print('STR',hex(va),word)
        except:pass
        pos+=1
funcs=sorted((e.struct.BeginAddress+base,e.struct.EndAddress+base) for e in pe.DIRECTORY_ENTRY_EXCEPTION)
begins=[a for a,b in funcs]
md=capstone.Cs(capstone.CS_ARCH_X86,capstone.CS_MODE_64)
def findfunc(v):
    i=bisect.bisect_right(begins,v)-1
    if i>=0 and funcs[i][0]<=v<funcs[i][1]:return funcs[i]
    return None
def dump(lo,hi):
    print('FUNCTION',hex(lo),hex(hi), 'fileoffset',hex(pe.get_offset_from_rva(lo-base)))
    for i in md.disasm(raw[lo-start:hi-start],lo):
        print(f'{i.address:016x} {i.bytes.hex():24} {i.mnemonic:8} {i.op_str}')
# x64 RIP-relative LEA, REX.W plus 8d and ModRM mod=00 r/m=101.
import re
seen=set()
for m in re.finditer(rb'[\x48-\x4f]\x8d[\x05\x0d\x15\x1d\x25\x2d\x35\x3d]',raw):
    o=m.start()
    addr=start+o+7+struct.unpack_from('<i',raw,o+3)[0]
    if addr not in targets:continue
    f=findfunc(start+o)
    print('XREF',hex(start+o),targets[addr],f)
    if not f:continue
    if f in seen:continue
    seen.add(f)
    dump(*f)
    idx=bisect.bisect_left(begins,f[0])
    if 'attire count:' in targets[addr] or 'ATTIRE_LOG' in targets[addr]:
        # The adjacent pair hook is often emitted nearby.
        for q in funcs[max(0,idx-3):idx+4]:
            if q not in seen and q[1]-q[0]<8192:
                seen.add(q);dump(*q)
