"""WebGL ビルドの出力を、公開用のフォルダへ組み直す。 python3 -I pack_web.py <ビルド出力> <公開用フォルダ>
公開先が配るのは html / js / json / wasm / 画像 / mp3 などに限られ、独自の形式は断られる(415)。そこで
  Build/*.data      -> base64 の JSON に分ける(つなぎ方は Build/parts.js。戻すのは WebGLTemplates/DentalRegalia/index.html)
  tk/maps/*.drmp    -> {"images":["data:image/…",…],"map":{…}} の JSON(読むのは MapPackLoader.ParseWeb)
どれも縮めたり隠したりはしていない(中身をそのまま読める)。"""
import sys,os,json,shutil,base64,struct
src,dst=map(os.path.abspath,sys.argv[1:3]); LIM=6*1024*1024
if os.path.exists(dst): assert any(os.path.exists(os.path.join(dst,m)) for m in ('.packed','.packing')),'公開用フォルダではない'; shutil.rmtree(dst)
os.makedirs(dst+'/Build'); open(dst+'/.packing','w').close(); man={}
b64=lambda b: base64.b64encode(b).decode()
def drmp(d):
    assert d[:4]==b'DRMP'; n=struct.unpack_from('<I',d,8)[0]; js=d[12:12+n].decode(); json.loads(js); p=12+n; k=struct.unpack_from('<I',d,p)[0]; p+=4; im=[]
    for _ in range(k):
        l=struct.unpack_from('<I',d,p)[0]; b=d[p+4:p+4+l]; p+=4+l
        im.append('data:image/'+('png' if b[:4]==b'\x89PNG' else 'jpeg')+';base64,'+b64(b))
    return '{"images":'+json.dumps(im,separators=(',',':'))+',"map":'+js+'}'
for r,_,fs in os.walk(src):
    for f in fs:
        a=os.path.join(r,f); rel=os.path.relpath(a,src); b=os.path.join(dst,rel); os.makedirs(os.path.dirname(b),exist_ok=True)
        if rel=='Build/parts.js': continue
        if f.endswith('.data'):
            raw=open(a,'rb').read(); names=[]
            for i in range(0,len(raw),LIM):
                n=f"{f.replace('.','_')}_{i//LIM}.json"; names.append(n)
                json.dump({'part':i//LIM,'encoding':'base64','data':b64(raw[i:i+LIM])},open(f'{dst}/Build/{n}','w'))
            man[f]={'files':names,'size':len(raw)}
        elif f.endswith('.drmp'): open(b[:-5]+'.json','w').write(drmp(open(a,'rb').read()))
        else: shutil.copy2(a,b)
open(dst+'/Build/parts.js','w').write('window.DR_PARTS='+json.dumps(man,separators=(',',':'))+';\n')
os.rename(dst+'/.packing',dst+'/.packed')   # 全部 書き終えた 印(途中で 開かれないように 最後に 置く)
al=[os.path.join(r,f) for r,_,fs in os.walk(dst) for f in fs if f!='.packed']; big=max((os.path.getsize(p),os.path.relpath(p,dst)) for p in al)
print('ファイル',len(al),'合計',sum(map(os.path.getsize,al))>>20,'MB 最大',big[0]>>20,'MB',big[1]); bad=[p for p in al if os.path.getsize(p)>32<<20]
if bad or len(al)>512: sys.exit('公開の上限(1ファイル 32MiB・512 個)を超えている: '+str(bad))
