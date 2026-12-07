import sys, hashlib
from pathlib import Path
import pefile, capstone

original=Path(sys.argv[1]).read_bytes()
expected='f01328afd9ce467a153623ee736f2f0f21612c0a22e3a9ce6b2aceaa830eef06'
assert hashlib.sha256(original).hexdigest()==expected
# Compare attire count to 1 rather than 2. Same lower-bound check in both
# hook paths and the allocation loop; no branch or layout changes.
changes=[
    (0x48200cb, '4883f902721183b88801000000', 3, 'count hook'),
    (0x48203bd, '4183f80272208b8988010000', 3, 'name/unlock hook'),
    (0x48457c6, '83bc08e80000000272c0488d3c08', 7, 'pair allocation'),
]
out=bytearray(original)
pe=pefile.PE(data=original)
md=capstone.Cs(capstone.CS_ARCH_X86,capstone.CS_MODE_64)
for offset,signature,index,name in changes:
    before=bytes.fromhex(signature)
    assert original[offset:offset+len(before)]==before, name
    out[offset+index]=1
    addr=pe.OPTIONAL_HEADER.ImageBase+pe.get_rva_from_offset(offset)
    pre=list(md.disasm(before,addr))
    post=list(md.disasm(bytes(out[offset:offset+len(before)]),addr))
    assert pre[0].mnemonic==post[0].mnemonic=='cmp'
    assert pre[0].op_str.endswith(', 2') and post[0].op_str.endswith(', 1')
    assert pre[1].mnemonic==post[1].mnemonic=='jb'
    assert pre[1].op_str==post[1].op_str
    print(name,hex(offset), pre[0].mnemonic,pre[0].op_str,'->',post[0].mnemonic,post[0].op_str, 'unchanged branch',post[1].op_str)
    for n in range(5):
        # cmp unsigned; jb skips when n < immediate. The binary threshold
        # is the only changed operand. Existing 2-4 paths remain identical.
        old_skip=n<2; new_skip=n<1
        assert (old_skip!=new_skip)==(n==1)
diff=[i for i,(a,b) in enumerate(zip(original,out)) if a!=b]
assert diff==[offset+i for offset,_,i,_ in changes],diff
print('Original SHA256',expected)
print('Patched SHA256',hashlib.sha256(out).hexdigest())
print('EXACT changed byte offsets:',*[hex(i) for i in diff])
print('PASS: 3 original cmp instructions verified and changed; unchanged branch targets; no other bytes changed.')
