"""WebGL ビルドの出力を、公開用のフォルダへ組み直す。 python3 -I pack_web.py <ビルド出力> <公開用フォルダ>
data と wasm は gzip で縮め、1つ 20MB までに分ける(公開先は 1 ファイル 32MiB まで)。つなぎ方は Build/parts.js に書く。"""
import sys,os,gzip,json,shutil
src,dst=map(os.path.abspath,sys.argv[1:3]); LIM=20*1024*1024
if os.path.exists(dst): assert os.path.exists(os.path.join(dst,'.packed')),'公開用フォルダではない'; shutil.rmtree(dst)
os.makedirs(dst+'/Build'); open(dst+'/.packed','w').close(); man={}
for r,_,fs in os.walk(src):
    for f in fs:
        a=os.path.join(r,f); rel=os.path.relpath(a,src)
        if rel=='Build/parts.js': continue
        if rel.startswith('Build/') and f.endswith(('.data','.wasm')):
            raw=open(a,'rb').read(); z=gzip.compress(raw,9,mtime=0); names=[]
            for i in range(0,len(z),LIM): n=f"{f.replace('.','_')}_{i//LIM}.bin"; open(f'{dst}/Build/{n}','wb').write(z[i:i+LIM]); names.append(n)
            man[f]={'files':names,'size':len(raw),'type':'application/wasm' if f.endswith('.wasm') else 'application/octet-stream'}; print(f,len(raw)>>20,'MB ->',len(z)>>20,'MB')
        else: b=os.path.join(dst,rel); os.makedirs(os.path.dirname(b),exist_ok=True); shutil.copy2(a,b)
open(dst+'/Build/parts.js','w').write('window.DR_PARTS='+json.dumps(man,separators=(',',':'))+';\n')
al=[os.path.join(r,f) for r,_,fs in os.walk(dst) for f in fs if f!='.packed']; print('ファイル',len(al),'合計',sum(map(os.path.getsize,al))>>20,'MB 最大',max((os.path.getsize(p)>>10,os.path.relpath(p,dst)) for p in al))
