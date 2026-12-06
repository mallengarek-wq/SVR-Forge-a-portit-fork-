"""Assemble the approved V28 binaries, never substitute an upstream build."""
import base64, hashlib, json, pathlib, zipfile
from pathlib import Path
def sha(b): return hashlib.sha256(b).hexdigest()
def checked(b,expected):
    if sha(b)!=expected: raise RuntimeError("SHA256 mismatch: "+sha(b)+" != "+expected)
    return b
base=Path('base.zip')
checked(base.read_bytes(),'eb4c716aa65c48dc213e92833e3088d50482310f29e6b95f331b5e31ec631cd1')
prefix='PortIT-Editor-V20/builds/20261204-162837-772/'
with zipfile.ZipFile(base) as z:
    if z.testzip(): raise RuntimeError('Corrupt base')
    files={n[len(prefix):]:z.read(n) for n in z.namelist() if n.startswith(prefix) and not n.endswith('/')}
assert len(files)==240, len(files)
# Exact byte differences from the previously tested V20.8 layout/branding.
ui=bytearray(checked(files['PortIT.dll'],'aac4558b97b2a5aeaad0724d84ccaff7842ad568651fb68952ea95e62efca1de'))
diff=[[23836,"AA=="],[23838,"AAAA"],[23842,"AAAA"],[23847,"AAA="],[23850,"AAAA"],[23855,"AAA="],[23858,"AAAA"],[23863,"AAA="],[23866,"AAA="],[23870,"AAA="],[23873,"AAA="],[23877,"AAA="],[23880,"AAA="],[23884,"AA=="],[23886,"NgM="],[34836,"AA=="],[34838,"AAAA"],[34842,"AAAAAA=="],[34847,"AAA="],[34850,"AAAAAA=="],[34855,"AAA="],[34858,"AAAAAA=="],[34863,"AAA="],[34866,"AAAA"],[34870,"AAA="],[34873,"AAA="],[34877,"AAA="],[34880,"AAAA"],[34884,"AA=="],[34886,"NgM="],[54031,"4JA="],[62653,"oJQ="],[62668,"IIc="],[62978,"QA=="],[65192,"4JA="],[65267,"4HE="],[67722,"wGw="],[68728,"GA=="],[70774,"GA=="],[97406,"AAAA"],[97410,"AAAA"],[97415,"AA=="],[395675,"Uw=="],[395677,"dg=="],[395679,"Ug=="],[395681,"IA=="],[395683,"Rg=="],[395685,"bw=="],[395687,"cg=="],[395689,"Zw=="],[395691,"ZQ=="],[395693,"IA=="],[395695,"FCAg"],[395699,"RQ=="],[395701,"ZABp"],[395705,"dA=="],[395707,"bw=="],[395709,"cg=="],[395711,"IA=="],[395713,"Vg=="],[395715,"Mg=="],[395717,"MA=="],[395719,"Lg=="],[395721,"OA=="],[395723,"IA=="],[395725,"KA=="],[395727,"dA=="],[395729,"ZQ=="],[395731,"cw=="],[395733,"dA=="],[395735,"ZQ=="],[395737,"KQ=="],[395739,"IA=="],[395741,"IA=="],[395743,"IA=="],[395745,"IA=="],[395747,"IA=="]]
for pos,val in diff:
    data=base64.b64decode(val);ui[pos:pos+len(data)]=data
files['PortIT.dll']=checked(bytes(ui),'7f42b7c032ae7533b729fd84aa9eb01047550b6a502dd12c10d18a9c7b91fe51')
def dump(o):return (json.dumps(o,indent=2,ensure_ascii=False)+'\n').encode()
d=json.loads(files['PortIT.deps.json']); t=d['targets'][d['runtimeTarget']['name']]
t['PortIT/1.4.1']['dependencies']['Forge.Media']='1.0.0'
t['Forge.Media/1.0.0']={'dependencies':{'Avalonia':'11.3.20','Lib.Harmony':'2.4.2'},'runtime':{'Forge.Media.dll':{}}}
t['Lib.Harmony/2.4.2']={'runtime':{'0Harmony.dll':{}}}
d['libraries'].update({k:{'type':'project','serviceable':False,'sha512':''} for k in ['Forge.Media/1.0.0','Lib.Harmony/2.4.2']})
files['PortIT.deps.json']=checked(dump(d),'896974d31d7c4fe150c217e896b77efda8af6fe60b6f8f3f6f85d5c316e24a87')
d=json.loads(files['PortIT.runtimeconfig.json']);d['runtimeOptions']['configProperties']['STARTUP_HOOKS']='Forge.Media'
files['PortIT.runtimeconfig.json']=checked(dump(d),'059b86e91683d2e7b937a5d718bfb82645af331ca43c639c4e7f9358899109b4')
for key,path,expected in [
('0Harmony.dll','ci/harmony/0Harmony.dll','fd77b88724f4104440df0cf979a851d35eec75ea3a7e86297d04abe47c71aff6'),
('Forge.Media.dll','ci/v28/Forge.Media.dll','8105fee522ae7bd2f66752a421479f836f5afafcf53386c9d9674609f27c4c49'),
('Forge.Video.exe','ci/video/Forge.Video.exe','8542b0b773960080e123817ca08ad7f632204c1f13dcbac08f22a73c6c6a0c27'),
('Video/ffmpeg.exe','ci/video/Video/ffmpeg.exe','3823cb2308b8543acd286a5e12b212b6d681764db6530ee54ec5021e961f79dd')]:
    files[key]=checked(Path(path).read_bytes(),expected)
checked(files['PortIT.exe'],'0af0783f9853998c5716a69a24f8f4b4112fe2a5827b47991f059149bc68f263')
checked(files['PortIT.Engine.dll'],'c8ed80ddd544742554d9ac262780df35c04c0dbfcde4e1a34c0f364be8211ea5')
for n in ['BUILD-VERSION.txt','LICENSE.txt','SOURCE.txt']:
    files['Video/'+n]=Path('ci/video/Video',n).read_bytes()
files['LICENCA-BINK.txt']=Path('compat/ForgeVideo/LICENSE-upstream.txt').read_bytes()
files['LICENSE-HARMONY.txt']=Path('release/HARMONY-LICENSE.txt').read_bytes()
# Public distribution does not include local debugging symbols or historical private test reports.
files={n:b for n,b in files.items() if not n.lower().endswith('.pdb')}
launcher=b'@echo off\r\nsetlocal\r\ncd /d "%~dp0Programa"\r\nif not exist "PortIT.exe" (\r\n  echo Extraia o ZIP inteiro antes de executar.\r\n  pause\r\n  exit /b 1\r\n)\r\nstart "" "%CD%\\PortIT.exe"\r\n'
root='SvR-Forge-V28/'
out=Path('SvR-Forge-V28-Windows-x64.zip')
with zipfile.ZipFile(out,'w',zipfile.ZIP_DEFLATED,compresslevel=5) as z:
    z.writestr(root+'ABRIR SVR FORGE.cmd',launcher)
    z.writestr(root+'LEIA-ME.txt',Path('release/V28.md').read_bytes())
    for n,b in sorted(files.items()):z.writestr(root+'Programa/'+n,b)
with zipfile.ZipFile(out) as z:
    assert z.testzip() is None
    for n,b in files.items():assert z.read(root+'Programa/'+n)==b
Path('SHA256SUMS.txt').write_text(sha(out.read_bytes())+'  '+out.name+'\n')
print('Approved V28 runtime hashes matched; ZIP integrity verified:',out.stat().st_size)
