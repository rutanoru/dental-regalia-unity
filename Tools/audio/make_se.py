"""効果音。TK の合成音(core.js SE_DEF)の名前に合わせ、音を作り直したもの。1つのファイルにまとめる。
形式: "DRSE" | uint32 件数 | (uint8 名前長 | 名前 | uint32 サンプル数)×件数 | int16 PCM(モノラル 32kHz)を順に"""
import numpy as np, struct, os
from synth import noise, SR
from scipy.signal import resample_poly, sosfilt, butter
FS=32000
def T(d): return np.arange(int(d*SR))/SR
def tone(f0,f1,d,g=.5,k=6,h=(1,.3,.12),a=.004,dl=0.):
    t=T(d); f=f0*(f1/f0)**(t/d); p=2*np.pi*np.cumsum(f)/SR
    x=sum(v*np.sin((i+1)*p) for i,v in enumerate(h))*np.exp(-t/d*k)*np.clip(t/a,0,1)*g
    return np.r_[np.zeros(int(dl*SR)),x]
def nz(d,g=.5,k=6,lo=None,hi=None,a=.002,dl=0.,sw=None):
    t=T(d); x=noise(len(t),lo,hi)
    if sw:   # 帯域を動かす(風切り)
        n=len(t); x=noise(n); out=np.zeros(n); m=12
        for i in range(m):
            s,e=i*n//m,(i+1)*n//m; c=sw[0]*(sw[1]/sw[0])**(i/(m-1)); y=sosfilt(butter(2,[c*.6,min(c*1.6,20000)],'bp',fs=SR,output='sos'),x); out[s:e]=y[s:e]
        x=out*2
    x=x/np.abs(x).max()*np.exp(-t/d*k)*np.clip(t/a,0,1)*g
    return np.r_[np.zeros(int(dl*SR)),x]
def bell(f,d,g=.4,dl=0.,k=5): return mix(tone(f,f,d,g,k,(1,0,0,.35,0,0,.12),.002,dl),tone(f*2.76,f*2.76,d*.4,g*.25,7,(1,),.002,dl))
def mix(*xs):
    n=max(map(len,xs)); o=np.zeros(n)
    for x in xs: o[:len(x)]+=x
    return o
def echo(x,d=.09,g=.35,n=3):
    o=np.zeros(len(x)+int(d*n*SR)); 
    for i in range(n+1): s=int(i*d*SR); o[s:s+len(x)]+=x*g**i
    return o
sh=lambda fs,st,d,g=.3: mix(*[bell(f,d,g,i*st) for i,f in enumerate(fs)])
SE=dict(
 cursor=lambda:tone(1250,1400,.05,.32,5,(1,.2)), ok=lambda:mix(bell(1047,.14,.3),bell(1568,.22,.3,.05)), cancel=lambda:mix(tone(620,420,.12,.36,5)),
 buzzer=lambda:mix(tone(155,145,.13,.4,3,(1,.8,.7,.5,.4)),tone(155,145,.16,.4,3,(1,.8,.7,.5,.4),dl=.15)),
 hit=lambda:mix(nz(.16,.7,8,300,5000),tone(190,60,.18,.7,6)), crit=lambda:mix(nz(.3,.8,7,300,9000),tone(240,45,.32,.9,5),nz(.12,.5,5,sw=(5000,1500))),
 hurt=lambda:mix(nz(.2,.5,7,100,2500),tone(150,60,.24,.7,5,(1,.5,.3))), sword=lambda:mix(nz(.2,.6,4,sw=(1500,7000)),bell(3100,.3,.12,.06,6)),
 slash=lambda:nz(.22,.7,4,sw=(7000,1400)), attack=lambda:nz(.15,.5,4,sw=(1200,4500)),
 magic=lambda:echo(mix(tone(420,1700,.35,.3,3,(1,.4,.2)),sh([1319,1760,2217],.07,.3,.16))), chant=lambda:echo(sh([659,784,988,1319],.06,.35,.2)),
 fire=lambda:mix(nz(.7,.8,4,80,1800,.05),nz(.5,.4,4,sw=(400,2600)),tone(130,55,.5,.5,4)), ice=lambda:echo(sh([2637,3136,3951,3520,4699],.045,.35,.2),.07),
 thunder=lambda:mix(nz(.08,1,4,1500),nz(1.1,.9,5,30,900,.01,.05),tone(75,35,.8,.7,4,dl=.05)), quake=lambda:mix(nz(1.2,.9,3,25,260,.12),tone(48,38,1.1,.7,2.5,a=.1)),
 wind=lambda:nz(.7,.7,2,sw=(500,3500),a=.1), water=lambda:mix(nz(.6,.5,4,300,2600,.04),*[tone(500+i*170,900+i*210,.09,.2,4,dl=.05*i) for i in range(6)]),
 holy=lambda:echo(mix(sh([1047,1319,1568,2093,2637],.07,.8,.2),tone(523,523,.9,.2,2.5,a=.08)),.12), dark=lambda:mix(tone(220,60,.8,.5,3,(1,.7,.6,.4,.3)),nz(.7,.4,4,60,700,.06),tone(233,63,.8,.35,3)),
 heal=lambda:echo(sh([784,988,1175,1568],.08,.45,.24)), recovery=lambda:echo(sh([659,784,1047],.08,.4,.24)), revive=lambda:echo(sh([523,659,784,1047,1319,1568],.09,.7,.22),.12),
 up=lambda:mix(*[tone(440*2**(i/6),470*2**(i/6),.09,.3,3,dl=i*.06) for i in range(5)]), down=lambda:mix(*[tone(700*2**(-i/6),660*2**(-i/6),.09,.3,3,dl=i*.06) for i in range(5)]),
 lvl=lambda:echo(mix(*[tone(f,f,.13 if i<3 else .5,.3,3,(1,.5,.33,.2),dl=i*.1) for i,f in enumerate((523,659,784,1047))],sh([2093],0,.6,.12)),.1,.25),
 correct=lambda:mix(bell(1319,.25,.4),bell(1047,.5,.4,.14)), wrong=lambda:mix(tone(233,220,.16,.36,2,(1,.7,.5,.4)),tone(185,170,.3,.36,3,(1,.7,.5,.4),dl=.17)),
 chest=lambda:mix(nz(.12,.4,6,200,1800),tone(160,240,.16,.3,3),sh([1047,1319,1568,2093],.06,.4,.2)), door=lambda:mix(nz(.1,.5,8,80,900),tone(110,85,.2,.7,6),nz(.05,.3,6,800,3000,dl=.12)),
 stairs=lambda:mix(*[mix(nz(.07,.5,7,150,1400,dl=i*.13),tone(130-12*i,80,.09,.5,6,dl=i*.13)) for i in range(4)]), step=lambda:nz(.05,.25,7,200,1600),
 escape=lambda:mix(*[nz(.06,.4,6,400,2600,dl=i*.075) for i in range(5)]), enc=lambda:mix(nz(.5,.5,3,sw=(500,6000)),tone(180,900,.45,.35,1.5,(1,.7,.5,.3)),tone(270,1350,.45,.25,1.5,(1,.6,.4))),
 save=lambda:echo(sh([1175,1568,1976],.09,.5,.24)), load=lambda:echo(sh([1976,1568,1175],.09,.4,.22)), buy=lambda:mix(bell(1976,.1,.3),bell(2637,.45,.32,.07)), coin=lambda:mix(bell(2349,.09,.28),bell(3136,.4,.28,.06)),
 collapse=lambda:mix(nz(.5,.6,4,100,3000),tone(320,40,.5,.5,4,(1,.6,.4))), bossCollapse=lambda:mix(*[mix(nz(.6,.8,4,40,1800,dl=i*.28),tone(100-14*i,32,.6,.7,4,dl=i*.28)) for i in range(4)]),
 actorCollapse=lambda:mix(tone(400,90,.5,.5,3,(1,.5,.3)),nz(.25,.4,6,80,900,dl=.35)), boss=lambda:mix(tone(95,38,1.3,.9,2.5,(1,.8,.7,.5,.4,.3),.05),nz(1.2,.5,3,60,900,.1)),
 equip=lambda:mix(nz(.06,.5,6,800,5000),bell(1760,.3,.2,.03),nz(.05,.4,6,300,2000,dl=.09)), item=lambda:sh([1319,1760],.07,.3,.28), miss=lambda:nz(.18,.45,4,sw=(2500,900)), evade=lambda:nz(.2,.45,3,sw=(900,3800)),
 skill=lambda:mix(nz(.25,.35,3,sw=(900,5000)),sh([988,1319],.06,.3,.2)), poison=lambda:mix(*[tone(300+70*(i%3),180,.14,.36,3,(1,.4),dl=i*.09) for i in range(5)]),
 sleep=lambda:echo(tone(880,440,.6,.3,2.5,(1,.1),.05),.16), paralyze=lambda:mix(*[tone(900 if i%2 else 1300,500,.05,.35,2,(1,.8,.7,.6),dl=i*.045) for i in range(8)]), silence=lambda:tone(1200,200,.4,.35,3),
 drain=lambda:mix(tone(200,900,.5,.4,2,(1,.5,.3)),nz(.5,.3,2,sw=(3000,600))), teleport=lambda:echo(mix(tone(300,2600,.5,.3,1.5,(1,.4)),nz(.5,.3,2,sw=(600,7000)))), open=lambda:mix(nz(.3,.5,3,60,700,.03),tone(90,120,.3,.5,3)),
 crown=lambda:echo(sh([1047,1319,1568,2093,2637,3136],.1,.9,.2),.14,.4), chapter=lambda:echo(mix(bell(392,1.4,.4,0,3),bell(784,1.1,.2,.02,3)),.18,.4), page=lambda:nz(.09,.25,4,sw=(3000,6000)),
)
if __name__=='__main__':
    O=os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../DentalRegalia/Assets/Resources/Audio'); os.makedirs(O,exist_ok=True)
    head=b'';body=b''
    for k,f in SE.items():
        x=resample_poly(f(),320,441); x=x/max(1e-6,np.abs(x).max()); r=np.sqrt((x[np.abs(x)>.02]**2).mean()); x=x*min(.9,.2/r)
        x[-200:]*=np.linspace(1,0,200); p=(np.clip(x,-1,1)*32767).astype('<i2'); head+=bytes([len(k)])+k.encode()+struct.pack('<I',len(p)); body+=p.tobytes()
    open(O+'/se.bytes','wb').write(b'DRSE'+struct.pack('<I',len(SE))+head+body); print(len(SE),len(body)//1024,'KB')
