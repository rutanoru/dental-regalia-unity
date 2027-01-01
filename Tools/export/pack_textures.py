"""Resources/TK の絵(png/jpg)を TkTexture 用の .bytes に詰める。元の絵と .meta は Tools/export/art/TK へ移す(git に残る)。
使い方: python3 -I pack_textures.py   (何度流してもよい。Resources/TK に新しい png/jpg があれば、それだけ詰め直す)"""
import os, io, struct, shutil, sys
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image
from scipy.ndimage import uniform_filter
H=os.path.dirname(os.path.abspath(__file__)); RES=os.path.join(H,'../../DentalRegalia/Assets/Resources/TK'); ART=os.path.join(H,'art/TK')
# 点で描いた絵(chars / walk)は劣化なしの PNG。描きこんだ絵(敵・顔・立ち絵)は JPG(q92, 4:4:4)+ 劣化なしの透明度
KIND={'chars':(1,1,0),'walk':(1,1,0),'sv':(1,1,0),'enemies':(2,0,1),'faces':(2,0,1),'battlebacks':(3,0,0),'pic':(3,0,0),'scene':(3,0,0),'deco':(2,0,1)}
def fill(im):
    """透明な所の色を、まわりの色で埋める(JPG にした時に輪郭へ黒が にじまないように)"""
    a=np.asarray(im).astype(np.float32); al=a[...,3:]/255; rgb=a[...,:3]*(al>.5); w=(al>.5).astype(np.float32); out=rgb.copy(); have=w>0
    for r in (1,2,4,8,16,32,64,128):
        if have.all(): break
        bl=lambda x: uniform_filter(x,2*r+1,mode='constant')
        ww=bl(w[...,0]); c=np.stack([bl(rgb[...,i]) for i in range(3)],-1); ok=(ww>1e-3)[...,None]&~have
        out=np.where(ok,c/np.maximum(ww,1e-3)[...,None],out); have|=ok
    keep=al>.02; out=np.where(keep&(al<=.5),a[...,:3],out); return Image.fromarray(out.clip(0,255).astype('u1'))
def one(job):
    d,rel=job; k,pt,mip=KIND[d]; src=os.path.join(RES,rel); im=Image.open(src); b=io.BytesIO(); tail=b''
    if k==3: body=open(src,'rb').read()
    else:
        im=im.convert('RGBA')
        if k==1: im.save(b,'PNG',optimize=True); body=b.getvalue()
        else:
            fill(im).save(b,'JPEG',quality=92,subsampling=0,optimize=True); body=b.getvalue(); c=io.BytesIO(); im.getchannel('A').save(c,'PNG',optimize=True); tail=struct.pack('<i',len(c.getvalue()))+c.getvalue()
    out=os.path.splitext(src)[0]+'.bytes'; open(out,'wb').write(b'DRTX'+bytes([k,pt,mip,0])+struct.pack('<i',len(body))+body+tail)
    dst=os.path.join(ART,rel); os.makedirs(os.path.dirname(dst),exist_ok=True); shutil.move(src,dst)
    if os.path.exists(src+'.meta'): os.remove(src+'.meta')
    return d,os.path.getsize(out)
if __name__=='__main__':
    jobs=[(d,os.path.relpath(os.path.join(r,f),RES)) for d in KIND for r,_,fs in os.walk(os.path.join(RES,d)) for f in fs if f.endswith(('.png','.jpg'))]
    tot={}
    with ProcessPoolExecutor(3) as ex:
        for d,s in ex.map(one,jobs,chunksize=8): tot[d]=tot.get(d,0)+s
    print(len(jobs),{k:f'{v//1024}KB' for k,v in tot.items()})
