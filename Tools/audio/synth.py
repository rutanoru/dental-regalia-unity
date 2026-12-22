"""小さな合成器(numpy だけ)。外の音源は使わない。"""
import numpy as np, re
from functools import lru_cache
SR = 44100
rng = np.random.default_rng(7)
_N = {'C':0,'D':2,'E':4,'F':5,'G':7,'A':9,'B':11}

def midi(n):
    m = re.match(r'([A-G])(b|#)?(-?\d)$', n)
    return _N[m[1]] + {'b':-1,'#':1,None:0}[m[2]] + 12*(int(m[3])+1)
def hz(m): return 440.0*2**((m-69)/12)

def env(n, a, d, s, r_n):
    """n=鳴らす長さ, r_n=余韻。a,d は秒"""
    a_n=max(1,int(a*SR)); d_n=max(1,int(d*SR)); e=np.empty(n+r_n)
    t=np.arange(n)
    body=np.where(t<a_n, t/a_n, s+(1-s)*np.exp(-(t-a_n)/d_n*3))
    e[:n]=body; e[n:]=body[-1]*np.exp(-np.arange(r_n)/max(1,r_n)*6)
    return e

def add(f, n, amps, vib=0., vr=5.2, vd=.25, decay=None, inh=0., ph=None):
    """倍音の足し合わせ。decay(k)=倍音ごとの減り方(1/秒)"""
    t=np.arange(n)/SR
    v=1+vib*np.sin(2*np.pi*vr*t)*np.clip((t-vd)/.3,0,1) if vib else 1.
    phase=2*np.pi*np.cumsum(np.full(n,f)*v)/SR
    out=np.zeros(n)
    for k,a in enumerate(amps,1):
        fk=f*k*np.sqrt(1+inh*k*k)
        if fk>SR*.42 or a==0: continue
        w=np.sin(phase*(fk/f)+(0 if ph is None else ph[k%len(ph)]))
        if decay: w=w*np.exp(-t*decay(k))
        out+=a*w
    return out

def noise(n, lo=None, hi=None):
    x=rng.standard_normal(n); X=np.fft.rfft(x); fr=np.fft.rfftfreq(n,1/SR)
    g=np.ones_like(fr)
    if lo: g*=1/(1+(lo/np.maximum(fr,1))**4)
    if hi: g*=1/(1+(fr/hi)**4)
    return np.fft.irfft(X*g,n)

@lru_cache(maxsize=4000)
def note(inst, m, ms):
    f=hz(m); n=max(1,int(ms*SR/1000)); PH=(0.3,1.7,2.9,4.1,5.3)
    if inst=='strings':
        r=int(.35*SR); N=n+r; am=[1/k**1.15*np.exp(-k*f/5200) for k in range(1,26)]
        x=sum(add(f*2**(c/1200),N,am,.0035,5+i*.4,.2,ph=np.roll(PH,i)) for i,c in enumerate((-7,0,8)))/3
        return x*env(n,min(.12,ms/3000),.6,.85,r)*.55
    if inst=='pad':
        r=int(.9*SR); N=n+r; am=[1/k**1.6*np.exp(-k*f/2600) for k in range(1,16)]
        x=sum(add(f*2**(c/1200),N,am,.002,4+i*.3,.4,ph=np.roll(PH,i)) for i,c in enumerate((-6,6)))/2
        return x*env(n,min(.45,ms/2200),1.,.9,r)*.6
    if inst=='choir':
        r=int(.7*SR); N=n+r
        fm=lambda q: sum(g*np.exp(-((q-c)/b)**2) for c,b,g in ((700,160,1),(1150,200,.6),(2700,350,.22),(3400,400,.1)))+.04
        am=[fm(f*k)/k**.35 for k in range(1,30)]
        x=sum(add(f*2**(c/1200),N,am,.006,4.6+i*.5,.25,ph=np.roll(PH,i)) for i,c in enumerate((-9,1,10)))/3
        return x*env(n,min(.22,ms/2500),1,.9,r)*.5
    if inst=='flute':
        r=int(.16*SR); N=n+r; x=add(f,N,[1,.28,.12,.04,.015],.006,5.4,.25)+noise(N,f*1.5,f*5)*.012
        return x*env(n,.05,.5,.85,r)*.6
    if inst=='oboe':
        r=int(.14*SR); N=n+r; x=add(f,N,[.5,.75,1,.55,.35,.25,.16,.1,.06,.03],.005,5.2,.25)
        return x*env(n,.04,.4,.85,r)*.34
    if inst=='horn':
        r=int(.22*SR); N=n+r; br=1.0
        x=add(f,N,[1,.8,.55,.35,.2,.11,.06,.03],.003,4.8,.35); y=add(f,N,[0,.2,.4,.5,.45,.35,.25,.16,.1])
        t=np.arange(N)/SR; x=x+y*np.exp(-t*5)*.5
        return x*env(n,.05,.5,.8,r)*.42
    if inst=='brass':
        r=int(.14*SR); N=n+r; t=np.arange(N)/SR
        x=add(f,N,[1/k**.7*np.exp(-k*f/3800) for k in range(1,22)],.003,5.5,.3)
        lo=add(f,N,[1,.6,.3]); b=np.clip(t/.05,0,1)*np.exp(-t*.8)
        return (lo*(1-b*.6)+x*b)*env(n,.025,.35,.78,r)*.34
    if inst=='harp':
        N=max(n,int(1.6*SR)); am=[1/k**1.3 for k in range(1,14)]
        x=add(f,N,am,decay=lambda k:1.6+.9*k+f/900); return x*env(N-900,.002,.01,1,900)*.6
    if inst=='piano':
        N=max(n+int(.35*SR),int(.5*SR)); am=[1,.55,.32,.2,.13,.09,.06,.045,.03,.02,.014]
        x=add(f,N,am,decay=lambda k:.55+.5*k+f/1400,inh=.00025)+.4*add(f*1.0009,N,am,decay=lambda k:.7+.6*k+f/1200)
        x[:int(.02*SR)]+=noise(int(.02*SR),400,3000)*np.linspace(.05,0,int(.02*SR))
        e=np.ones(N); r=N-n if N>n else 1; e[-r:]*=np.exp(-np.arange(r)/r*6); e[:60]*=np.linspace(0,1,60); return x*e*.5
    if inst=='celesta':
        N=int(1.9*SR); x=add(f,N,[1,0,.0,.32,0,0,0,.06],decay=lambda k:1.7+k*.9)+.18*add(f*2.76,N,[1],decay=lambda k:7)
        return x*env(N-900,.002,.01,1,900)*.5
    if inst=='bass':
        r=int(.08*SR); N=n+r; x=add(f,N,[1,.6,.35,.2,.12,.07,.04],decay=lambda k:.5+.8*k)
        return x*env(n,.006,.3,.85,r)*.75
    if inst=='organ':
        r=int(.12*SR); N=n+r; x=add(f/2,N,[.5,1,.35,.7,0,.35,0,.4,0,0,0,.2,0,0,0,.14])
        return x*env(n,.03,.3,1,r)*.32
    if inst=='pizz':
        N=int(.6*SR); x=add(f,N,[1,.5,.3,.14,.07],decay=lambda k:6+4*k); return x*env(N-900,.003,.01,1,900)*.8
    raise KeyError(inst)

@lru_cache(maxsize=200)
def drum(kind, v=0):
    if kind=='kick':
        n=int(.35*SR); t=np.arange(n)/SR; return np.sin(2*np.pi*(48*t+ 60*(1-np.exp(-t*30))/30*2))*np.exp(-t*11)*1.0+noise(n,1500,5000)*np.exp(-t*220)*.12
    if kind=='snare':
        n=int(.28*SR); t=np.arange(n)/SR; return (noise(n,1200,9000)*np.exp(-t*20)*.32+np.sin(2*np.pi*190*t)*np.exp(-t*26)*.45)
    if kind=='hat':
        n=int(.08*SR); t=np.arange(n)/SR; return noise(n,7000,15000)*np.exp(-t*70)*.25
    if kind=='timp':
        n=int(1.3*SR); t=np.arange(n)/SR; f=hz(v); return sum(a*np.sin(2*np.pi*f*r*t)*np.exp(-t*d) for r,a,d in ((1,1,3),(1.5,.5,4.5),(1.98,.35,6),(2.44,.2,8)))*.8+noise(n,80,900)*np.exp(-t*45)*.2
    if kind=='crash':
        n=int(1.8*SR); t=np.arange(n)/SR; return noise(n,3500,14000)*np.exp(-t*2.6)*.24
    if kind=='tri':
        n=int(.9*SR); t=np.arange(n)/SR; return (np.sin(2*np.pi*4200*t)+.6*np.sin(2*np.pi*6900*t))*np.exp(-t*5)*.07
    if kind=='tom':
        n=int(.5*SR); t=np.arange(n)/SR; return np.sin(2*np.pi*(85*t+4*(1-np.exp(-t*14))))*np.exp(-t*8)*.95
    raise KeyError(kind)

_Q={'':(0,4,7),'m':(0,3,7),'7':(0,4,7,10),'m7':(0,3,7,10),'dim':(0,3,6),'maj7':(0,4,7,11)}
def chord(c):
    """'Bm/D' → (低音のpc, [pc...])"""
    b=None
    if '/' in c: c,b=c.split('/')
    m=re.match(r'([A-G][b#]?)(.*)$',c); r=midi(m[1]+'4')%12
    return (midi(b+'4')%12 if b else r, [(r+i)%12 for i in _Q[m[2]]])
def voice(pcs, lo, cnt=None):
    """lo 以上で下から積む"""
    out=[]; p=lo
    while len(out)<(cnt or len(pcs)):
        if p%12 in pcs: out.append(p)
        p+=1
    return out

class Song:
    def __init__(s, bpm, beats, tail=3.0):
        s.bpm=bpm; s.beats=beats; s.b=60/bpm; s.len=int(round(beats*s.b*SR)); s.tail=int(tail*SR)
        s.L=np.zeros(s.len+s.tail+SR*3); s.R=np.zeros_like(s.L); s.WL=np.zeros_like(s.L); s.WR=np.zeros_like(s.L)
    def put(s, x, beat, g=1., pan=0., wet=.25, jit=0.):
        i=int((beat*s.b+jit)*SR); i=max(0,i); n=min(len(x),len(s.L)-i)
        if n<=0: return
        l=g*np.cos((pan+1)*np.pi/4)*1.2; r=g*np.sin((pan+1)*np.pi/4)*1.2
        s.L[i:i+n]+=x[:n]*l; s.R[i:i+n]+=x[:n]*r; s.WL[i:i+n]+=x[:n]*l*wet; s.WR[i:i+n]+=x[:n]*r*wet
    def n(s, inst, m, beat, dur, g=1., pan=0., wet=.25, leg=.96):
        s.put(note(inst,m,int(round(dur*leg*s.b*1000))),beat,g,pan,wet)
    def d(s, kind, beat, g=1., pan=0., wet=.12, v=0): s.put(drum(kind,v),beat,g,pan,wet)
    def mel(s, text, inst, at=0, g=1., pan=0., tr=0, wet=.3, leg=.96):
        b=at
        for bar in text.split('|'):
            st=b
            for tok in bar.split():
                p,d=tok.split(':'); d=float(d)
                if p!='R': s.n(inst,midi(p)+tr,b,d,g*(1.06 if abs(b-st)<1e-6 else 1),pan,wet,leg)
                b+=d
            assert abs((b-st)-s.bar)<1e-6, (bar,b-st)
        return b
    def render(s, rev=1.0, rt=1.9, peak=.89):
        """残響をかけ、[ループ本体 + 余韻] を返す"""
        n=int(rt*1.4*SR); t=np.arange(n)/SR; out=[]
        g=np.random.default_rng(3)
        from scipy.signal import fftconvolve, butter, sosfilt
        hp=butter(2,28,'hp',fs=SR,output='sos')
        for dry,wet in ((s.L,s.WL),(s.R,s.WR)):
            ir=g.standard_normal(n)*np.exp(-t*6.9/rt); ir=sosfilt(butter(2,[180,5200],'bp',fs=SR,output='sos'),ir)
            ir[:int(.012*SR)]=0; ir/=np.sqrt((ir**2).sum())
            y=dry+fftconvolve(wet,ir)[:len(dry)]*rev*1.6
            out.append(sosfilt(hp,y))
        y=np.stack(out,1)[:s.len+s.tail]
        y=np.tanh(y/np.abs(y).max()*1.5); f=int(.4*SR); y[-f:]*=np.linspace(1,0,f)[:,None]
        return y/np.abs(y).max()*peak
