import sys, subprocess, json, os, wave, tempfile
from concurrent.futures import ProcessPoolExecutor
import numpy as np, songs
OUT=os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../DentalRegalia/Assets/StreamingAssets/audio')
# ファイルの名前:TK に ある 曲は TK と 同じ or_〜(js/core.js AU_TAIL)。題・宿・全滅・環境音は そのまま
RAW={'title','inn','gameover'}|set(songs.BGS)
def fn(k): return k if k in RAW else 'or_'+k
def one(k):
    y=(songs.LOOPS[k][0] if k in songs.LOOPS else songs.BGS[k][0] if k in songs.BGS else songs.MES[k])()
    rms=np.sqrt((y**2).mean()); y=y*min(.89/np.abs(y).max(), .13/rms)   # 音量をそろえる
    w=os.path.join(tempfile.gettempdir(),f'drbgm_{k}.wav')
    with wave.open(w,'wb') as f: f.setnchannels(2); f.setsampwidth(2); f.setframerate(44100); f.writeframes((y*32767).astype('<i2').tobytes())
    subprocess.run(['ffmpeg','-loglevel','error','-y','-i',w,'-b:a','56k' if k in songs.BGS else '112k',f'{OUT}/{fn(k)}.mp3'],check=True); os.remove(w)
    return k, round(len(y)/44100,2), round(20*np.log10(np.sqrt((y**2).mean())),1), round(float(np.abs(y).max()),2)
if __name__=='__main__':
    os.makedirs(OUT,exist_ok=True); ks=sys.argv[1:] or list(songs.LOOPS)+list(songs.BGS)+list(songs.MES)
    with ProcessPoolExecutor(3) as ex:
        for r in ex.map(one,ks): print(*r)
    json.dump({fn(k):round(b*60/bpm,6) for k,(f,bpm,b) in songs.LOOPS.items()}|{k:v[1] for k,v in songs.BGS.items()},open(f'{OUT}/loops.json','w'))
