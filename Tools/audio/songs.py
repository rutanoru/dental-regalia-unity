"""曲はすべてこの作品のために書いたもの(既存曲の編曲・引用なし)。"""
from synth import *

def base(song, chords, bar, **k):
    """chords: 小節ごとに 'D' か 'G A'(半分ずつ)"""
    out=[]
    for i,c in enumerate(chords.split('|')):
        cs=c.split(); w=bar/len(cs)
        for j,x in enumerate(cs): out.append((i*bar+j*w,w)+chord(x))
    return out
def pads(s,ch,inst,lo,g,cnt=3,pan=.0,wet=.35):
    for b,w,bs,p in ch:
        for i,m in enumerate(voice(p,lo,cnt)): s.n(inst,m,b,w,g,pan+(i-1)*.35,wet,1.0)
def bass(s,ch,inst,lo,g,pat=None):
    for b,w,bs,p in ch:
        m=voice([bs],lo,1)[0]
        for o,d,iv in (pat or [(0,w,0)]):
            if o<w-1e-6: s.n(inst,m+iv,b+o,min(d,w-o),g,0,.12)
def arp(s,ch,inst,lo,g,step,order,pan=.3,wet=.35):
    k=0
    for b,w,bs,p in ch:
        v=voice(p,lo,max(order)+1); t=0
        while t<w-1e-6: s.n(inst,v[order[k%len(order)]],b+t,step,g*(1.1 if k%len(order)==0 else .9),pan,wet); t+=step; k+=1
def drums(s,bars,bar,pat,start=0):
    for i in range(start,bars):
        for kind,bt,g in pat: s.d(kind,i*bar+bt,g,{'hat':.3,'snare':.05}.get(kind,0))

T_A='A4:1.5 D5:.5 F#5:1 E5:1|E5:1.5 C#5:.5 A4:2|B4:1 D5:1 F#5:1.5 E5:.5|C#5:4|B4:1 D5:1 G5:1.5 F#5:.5|F#5:1 D5:1 A4:2|G4:1 B4:1 E5:1 F#5:.5 G5:.5|E5:3 A4:1'
T_B='A4:1.5 D5:.5 F#5:1 A5:1|G5:1 E5:1 C#5:1 E5:1|F#5:1.5 E5:.5 D5:1 B4:1|C#5:2 F#5:2|G5:1.5 F#5:.5 E5:1 D5:1|F#5:1 A5:1 D6:2|B5:1 G5:1 E5:1 C#5:1|D5:4'
T_C='F#5:2 D5:1 B4:1|C#5:1.5 A4:.5 F#4:2|G4:1 B4:1 D5:1 G5:1|F#5:3 E5:1|E5:1.5 F#5:.5 G5:1 B5:1|F#5:2 D5:2|B4:1 D5:1 E5:1 C#5:1|E5:4'
T_CH='D|A/C#|Bm|F#m|G|D/F#|Em7|A|D|A/C#|Bm|F#m|G|D/F#|Em7 A|D|Bm|F#m|G|D|Em|Bm|G A|A'
def title():
    s=Song(76,96); s.bar=4; ch=base(s,T_CH,4)
    pads(s,ch,'pad',50,.16); arp(s,ch,'harp',57,.2,.5,[0,1,2,3,4,3,2,1])
    bass(s,ch[8:],'strings',36,.3); s.mel(T_A,'oboe',0,.62,-.15); s.mel(T_B,'horn',32,.62,.1); s.mel(T_B,'strings',32,.3,-.2)
    s.mel(T_C,'flute',64,.55,.15); pads(s,ch[17:],'strings',55,.12)
    for b in (32,64): s.d('timp',b-.5,.35,v=45); s.d('timp',b,.5,v=38); s.d('crash',b,.35)
    return s.render(1.1,2.4)
def ending():
    s=Song(84,96,4); s.bar=4; ch=base(s,T_CH,4); ch=[(b,w,(x+3)%12,[(q+3)%12 for q in p]) for b,w,x,p in ch]
    arp(s,ch,'piano',53,.24,.5,[0,2,1,2,3,2,1,2],-.2); pads(s,ch,'strings',53,.13); bass(s,ch,'bass',36,.34,[(0,2,0),(2,2,0)])
    s.mel(T_A,'piano',0,.62,0,3); s.mel(T_A,'flute',0,.3,.2,3); s.mel(T_B,'horn',32,.6,.1,3); s.mel(T_B,'strings',32,.36,-.2,15)
    s.mel(T_C,'oboe',64,.5,-.1,3); s.mel(T_C,'strings',64,.3,.2,3); pads(s,ch[8:],'choir',57,.12)
    for i in range(8,24): s.d('timp',i*4,.38,v=41 if i%2==0 else 48)
    for b in (32,64): s.d('crash',b,.4)
    return s.render(1.1,2.4)

W_A='C5:1 F5:1 A5:1|G5:1.5 F5:.5 C5:1|D5:1 F5:1 Bb5:1|A5:2 F5:1|G5:1 Bb5:.5 A5:.5 G5:1|E5:1 G5:1 C5:1|F5:1.5 G5:.5 A5:1|G5:3'
W_B='C5:1 F5:1 A5:1|D6:1.5 C6:.5 A5:1|Bb5:1 G5:.5 F5:.5 D5:1|C5:1 F5:1 A5:1|Bb5:1 A5:1 G5:1|C6:1 Bb5:.5 G5:.5 E5:1|F5:3|C5:1 D5:1 E5:1'
W_C='F5:2 A5:1|E5:2 C5:1|D5:1 F5:1 G5:.5 F5:.5|C5:3|Bb4:1 D5:1 G5:1|F5:2 E5:.5 D5:.5|D5:1 F5:1 Bb5:1|G5:2 C5:1'
W_CH='F|F|Bb|F|Gm|C|F|C|F|Dm|Bb|F|Gm|C7|F|C|Dm|Am|Bb|F|Gm|Dm|Bb|C|F|Dm|Bb|F|Gm|C7|F|F'
def town():
    s=Song(112,96); s.bar=3; ch=base(s,W_CH,3)
    for b,w,bs,p in ch:
        s.n('pizz',voice([bs],41,1)[0],b,1,.5,-.1)
        for o in (1,2):
            for m in voice(p,57,3): s.n('pizz',m,b+o,.6,.2,.25)
    pads(s,ch,'strings',55,.075); s.mel(W_A,'flute',0,.6,-.1); s.mel(W_B,'flute',24,.6,-.1); s.mel(W_B,'celesta',24,.25,.3,12)
    s.mel(W_C,'oboe',48,.55,.1); arp(s,ch[16:24],'harp',60,.16,.5,[0,1,2,3,2,1]); s.mel(W_B.rsplit('|',1)[0]+'|F5:3','flute',72,.55,-.1); s.mel(W_B.rsplit('|',1)[0]+'|F5:3','oboe',72,.28,.15,-12)
    for i in range(32): s.d('tri',i*3,.7,.4)
    return s.render(.8,1.5)
def memory():
    s=Song(80,72); s.bar=3; ch=base(s,'|'.join(W_CH.split('|')[:24]),3)
    pads(s,ch,'pad',53,.12); arp(s,ch,'harp',53,.14,1,[0,2,3]); s.mel(W_A,'celesta',0,.6,0); s.mel(W_B,'celesta',24,.6,0); s.mel(W_C,'flute',48,.42,.1); s.mel(W_C,'celesta',48,.3,-.2)
    return s.render(1.3,2.6)
def castle():
    s=Song(88,64); s.bar=4; ch=base(s,'G|D/F#|Em|Bm|C|G/B|Am7|D|G|B7|Em|G7|C|Cm|G D|G',4)
    m='G4:1 B4:1 D5:1.5 G5:.5|F#5:1.5 E5:.5 D5:2|E5:1 G5:1 B5:1 A5:.5 G5:.5|F#5:2 D5:2|E5:1 C5:1 E5:1 G5:1|D5:1.5 C5:.5 B4:2|C5:1 E5:1 A5:1 G5:1|F#5:3 D5:1|G5:1.5 D5:.5 B4:1 D5:1|D#5:1 F#5:1 A5:1.5 B5:.5|G5:2 E5:1 B5:1|D6:1 B5:1 G5:1 F5:1|E5:1 G5:1 C6:1.5 B5:.5|G5:1 Eb5:1 C5:1 Eb5:1|D5:1 G5:1 F#5:1 A5:1|G5:4'
    s.mel(m,'horn',0,.6,.1); s.mel(m,'strings',0,.32,-.25); pads(s,ch,'strings',55,.12); bass(s,ch,'bass',36,.38,[(0,1,0),(1,1,7),(2,1,12),(3,1,7)])
    arp(s,ch,'harp',62,.17,.5,[0,1,2,1]); 
    for i in range(16): s.d('timp',i*4,.4,v=43 if i%2==0 else 38)
    for b in (0,32): s.d('crash',b,.25)
    return s.render(1.1,2.2)

F_A='D5:1.5 E5:.5 F5:1 A5:1|D5:3 A4:1|D5:1 F5:1 Bb5:1.5 A5:.5|G5:2 E5:1 C5:1|F5:1.5 G5:.5 A5:1 D6:1|Bb5:1 A5:1 G5:1 Bb5:1|A5:2 E5:1 C#5:1|E5:3 A4:1'
F_B='D5:1.5 E5:.5 F5:1 A5:1|D5:3 A4:1|D5:1 F5:1 Bb5:1.5 A5:.5|G5:2 E5:1 C5:1|F5:1.5 G5:.5 A5:1 D6:1|Bb5:1 G5:1 D5:1 E5:.5 F5:.5|E5:1 A5:1 G5:1 C#5:1|D5:4'
F_C='A5:1.5 C6:.5 A5:1 F5:1|G5:2 E5:1 G5:1|F5:1.5 E5:.5 D5:1 F5:1|D5:2 Bb4:1 D5:1|C5:1 F5:1 A5:1 C6:1|Bb5:.5 A5:.5 G5:1 C5:2|D5:1 F5:1 Bb5:1 D6:1|C6:2 Bb5:1 G5:1|A5:2 F5:1 A5:1|G5:1.5 A5:.5 G5:1 E5:1|F5:1 A5:1 D6:2|D6:1 C6:1 Bb5:1 A5:1|G5:1 Bb5:1 D6:1 Bb5:1|A5:2 F5:1 D5:1|E5:1 C#5:1 E5:1 G5:1|A5:4'
def field():
    s=Song(126,128); s.bar=4; ch=base(s,'Dm|Dm|Bb|C|Dm|Gm|A|A|Dm|Dm|Bb|C|Dm|Gm|A7|Dm|F|C|Dm|Bb|F|C|Bb|C|F|C|Dm|Bb|Gm|Dm|A|A7',4)
    bass(s,ch,'bass',36,.42,[(0,1.5,0),(1.5,.5,0),(2,1,7),(3,1,12)]); arp(s,ch,'strings',57,.13,.5,[0,2,1,2],.25,.2); pads(s,ch,'strings',50,.1)
    s.mel(F_A,'horn',0,.6,.1); s.mel(F_B,'horn',32,.55,.1); s.mel(F_B,'flute',32,.35,-.2,12); s.mel(F_C,'strings',64,.5,-.15); s.mel(F_C,'horn',64,.36,.15)
    drums(s,32,4,[('tom',0,.4),('snare',1,.13),('snare',1.5,.1),('tom',2,.3),('snare',3,.15),('snare',3.5,.1)])
    for b in (0,64,96): s.d('crash',b,.35)
    return s.render(.8,1.7)
def field2():
    s=Song(98,64); s.bar=4; ch=base(s,'Am|G|F|E|Am|Dm|E|E7|Am|G|F|C|Dm|Am|F E|Am',4)
    m='E5:2 A5:1 B5:1|D5:1 G5:1 B5:2|C6:1.5 B5:.5 A5:1 F5:1|G#5:3 E5:1|A5:1 C6:1 E6:2|D6:1.5 C6:.5 A5:1 F5:1|E5:1 G#5:1 B5:1 D6:1|B5:4|C6:1.5 B5:.5 A5:1 E5:1|D5:1 G5:1 B5:1 A5:1|A5:1 F5:1 C5:1 F5:1|G5:2 E5:2|F5:1 A5:1 D6:1 C6:1|C6:1 A5:1 E5:2|F5:1 A5:1 G#5:1 B5:1|A5:4'
    s.mel(m,'oboe',0,.52,-.1); s.mel('|'.join(m.split('|')[8:]),'strings',32,.33,.2); pads(s,ch,'pad',50,.15); arp(s,ch,'harp',57,.2,.5,[0,1,2,4,3,2,1,2])
    bass(s,ch,'bass',33,.36,[(0,2,0),(2.5,.5,7),(3,1,0)]); drums(s,16,4,[('tom',0,.34),('tom',2.5,.2),('hat',1,.4),('hat',3,.4)])
    return s.render(1.1,2.3)
def dungeon():
    s=Song(70,64); s.bar=4; ch=base(s,'Cm|Cm|Ab|Ab|Fm|Fm|G|G7|Cm|Db|Cm|Db|Fm|Ab|G|G7',4)
    m='R:1 G4:1 C5:1 Eb5:1|D5:2 R:2|R:1 Eb5:1 C5:1 Ab4:1|G4:2 R:2|R:1 F4:1 Ab4:1 C5:1|Db5:2 C5:2|B4:3 R:1|D5:1 B4:1 G4:2|R:1 Eb5:1 G5:1 C6:1|Db6:2 Ab5:2|G5:1 Eb5:1 C5:2|F5:1 Db5:1 Ab4:2|C5:1 F5:1 Ab5:2|G5:1 Eb5:1 C5:2|D5:1 F5:1 B5:2|G5:4'
    s.mel(m,'celesta',0,.45,.2,0,.6); pads(s,ch,'pad',43,.2,3,0,.4); bass(s,ch,'strings',24,.4); pads(s,ch[8:],'choir',55,.07)
    for i in range(16):
        s.d('timp',i*4,.28,v=36); s.d('timp',i*4+2.75,.14,v=36)
        if i%4==3: s.d('tri',i*4+2,.5,.6,.8)
    return s.render(1.5,3.2)
def abyss():
    s=Song(58,48); s.bar=4; ch=base(s,'Ebm|A|Ebm|A|B|Bb|Ebm|E|Abm|Ebm|F|Bb7',4)
    m='Bb4:2 Eb5:1 F5:1|E5:3 C#5:1|Gb5:2 F5:1 Eb5:1|E5:4|Eb5:2 Gb5:2|F5:3 D5:1|Eb5:1 Gb5:1 Bb5:2|B5:2 G#5:2|Ab5:2 Eb5:1 B4:1|Bb4:2 Gb5:2|F5:1 A5:1 C6:2|D6:2 Bb5:2'
    s.mel(m,'choir',0,.5,0,0,.6); pads(s,ch,'organ',46,.12,3,0,.4); bass(s,ch,'strings',27,.42)
    for i in range(12): s.d('timp',i*4,.4,v=39 if i%2==0 else 33); s.d('timp',i*4+3.5,.2,v=33)
    arp(s,ch[4:],'celesta',70,.1,1,[0,2,1,3],.5,.7)
    return s.render(1.6,3.6)

B_A='E5:1.5 G5:.5 F#5:1 E5:1|B4:2 E5:1 F#5:1|G5:1.5 A5:.5 G5:1 E5:1|F#5:2 D5:1 F#5:1|G5:1.5 B5:.5 A5:1 G5:1|E5:2 G5:1 B5:1|C6:1 B5:1 A5:1 E5:1|F#5:2 D#5:1 B4:1|E5:1 G5:1 B5:2|D6:1.5 C6:.5 B5:1 G5:1|A5:1 F#5:1 D5:1 A5:1|G5:2 E5:1 G5:1|C6:1 A5:1 E5:1 A5:1|B5:2 G5:1 E5:1|E5:1 G5:1 C6:1 E6:1|D#6:2 B5:2'
B_B='E5:3 G5:1|F#5:2 A5:2|G5:1 F#5:1 E5:2|B4:4|E5:1 G5:1 C6:2|D6:2 A5:2|B5:3 G5:1|F#5:1 D#5:1 B4:2|A5:1 C6:1 E6:1 C6:1|D6:1 B5:1 F#5:2|G5:1 C6:1 E6:2|D6:1 A5:1 F#5:2|C6:.5 B5:.5 A5:1 E5:1 A5:1|G5:1 E5:1 C5:1 E5:1|D#5:1 F#5:1 A5:1 B5:1|B5:4'
ROCK=[('kick',0,.62),('hat',.5,.5),('snare',1,.5),('hat',1.5,.5),('kick',2,.55),('kick',2.5,.4),('snare',3,.52),('hat',3.5,.5)]
def battle():
    s=Song(164,128); s.bar=4; ch=base(s,'Em|Em|C|D|Em|Em|Am|B7|Em|G|D|C|Am|Em|C|B|C|D|Em|Em|C|D|G|B7|Am|Bm|C|D|Am|C|B|B7',4)
    bass(s,ch,'bass',33,.5,[(i*.5,.5,[0,0,12,0,0,12,0,7][i]) for i in range(8)]); arp(s,ch,'strings',64,.15,.5,[0,1,2,1],.3,.15); pads(s,ch,'strings',52,.1)
    s.mel(B_A,'brass',0,.55,.05); s.mel(B_A,'strings',0,.25,-.3); s.mel(B_B,'strings',64,.5,-.1); s.mel(B_B,'flute',64,.28,.2,12); s.mel('|'.join(B_B.split('|')[8:]),'brass',96,.36,.1)
    drums(s,32,4,ROCK)
    for b in (0,32,64,96): s.d('crash',b,.5)
    for i in range(4): s.d('snare',126+i*.5,.35+.06*i)
    return s.render(.6,1.2)
def boss():
    s=Song(152,128); s.bar=4; ch=base(s,'Cm|Ab|Fm|G|Cm|Db|Fm|G|Cm|Eb|Bb|Ab|Fm|Cm|Db|G|Ab|Bb|Cm|Cm|Ab|Bb|Eb|G|Fm|Gm|Ab|Bb|Db|Db|G|G7',4)
    a='C5:1 Eb5:.5 D5:.5 C5:1 G4:1|Ab4:1 C5:1 Eb5:2|F5:1 Ab5:.5 G5:.5 F5:1 C5:1|D5:1 B4:1 G4:2|C5:1 Eb5:.5 D5:.5 C5:1 G5:1|Ab5:2 F5:1 Db5:1|C6:1 Ab5:1 F5:1 Ab5:1|G5:2 B5:2|C6:1.5 B5:.5 C6:1 G5:1|Bb5:1.5 Ab5:.5 G5:1 Eb5:1|F5:1 D5:1 Bb4:1 F5:1|Eb5:2 C5:2|Ab5:1 G5:1 F5:1 C5:1|G5:1 Eb5:1 C5:2|F5:1 Ab5:1 Db6:2|D6:1 B5:1 G5:2'
    b='C6:3 Bb5:.5 Ab5:.5|Bb5:2 F5:1 D5:1|Eb5:1 G5:1 C6:2|G5:4|Ab5:1 C6:1 Eb6:2|D6:1 Bb5:1 F5:2|G5:1 Bb5:1 Eb6:1 D6:1|D6:2 B5:2|C6:1 Ab5:1 F5:2|D6:1 Bb5:1 G5:2|Eb6:1 C6:1 Ab5:2|F6:1 D6:1 Bb5:2|F6:2 Db6:2|Ab5:4|G5:1 B5:1 D6:1 F6:1|D6:2 B5:2'
    s.mel(a,'brass',0,.52,.05); s.mel(a,'brass',0,.32,-.2,-12); s.mel(b,'strings',64,.5,-.1); s.mel(b,'choir',64,.3,.1,-12)
    bass(s,ch,'bass',29,.52,[(i*.5,.5,[0,0,0,1,0,0,7,0][i]) for i in range(8)]); arp(s,ch,'strings',60,.15,.25,[0,1,2,1],.3,.12); pads(s,ch,'organ',48,.06)
    drums(s,32,4,[('kick',0,.62),('kick',.75,.4),('snare',1,.5),('hat',.5,.5),('hat',1.5,.5),('kick',2,.55),('tom',2.5,.4),('snare',3,.5),('tom',3.5,.4)])
    for x in (0,32,64,96): s.d('crash',x,.5); s.d('timp',x,.6,v=36)
    return s.render(.7,1.5)
def lastboss():
    s=Song(142,96); s.bar=4; ch=base(s,'Dm|C|Bb|A|Dm|F|Gm|A|Bb|C|Dm|Bb|Gm|Dm|Eb|A|Dm|Bb|C|Dm|Gm|Dm|Eb|A7',4)
    a='A4:1.5 D5:.5 F5:1 E5:1|E5:1.5 C5:.5 G4:2|Bb4:1 D5:1 F5:1.5 E5:.5|C#5:4|A4:1.5 D5:.5 F5:1 A5:1|C6:1.5 A5:.5 F5:2|Bb5:1 G5:1 D5:1 G5:1|A5:2 C#5:1 E5:1|F5:1.5 G5:.5 F5:1 D5:1|E5:1 G5:1 C6:2|D6:1.5 C6:.5 A5:1 F5:1|D5:2 F5:1 Bb5:1|D6:1 Bb5:1 G5:2|A5:1 F5:1 D5:2|G5:1 Bb5:1 Eb6:2|C#6:2 E6:1 C#6:1'
    c='D6:4|F6:2 D6:2|E6:2 C6:2|D6:4|Bb5:2 D6:2|A5:4|G5:2 Bb5:2|A5:2 C#6:2'
    s.mel(a,'choir',0,.5,0,0,.4); s.mel(a,'brass',0,.36,.15); s.mel(c,'choir',64,.55,0,-12,.4); s.mel(c,'strings',64,.34,-.2); s.mel(c,'brass',64,.3,.2,-12)
    pads(s,ch,'organ',50,.1); arp(s,ch,'strings',62,.15,.25,[0,1,2,3,2,1],.3,.12); bass(s,ch,'bass',29,.5,[(i*.5,.5,[0,0,12,0,0,0,12,7][i]) for i in range(8)])
    drums(s,24,4,[('kick',0,.62),('snare',1,.48),('kick',1.5,.4),('kick',2,.55),('snare',3,.5),('tom',3.5,.4),('hat',.5,.5),('hat',2.5,.5)])
    for i in range(24): s.d('timp',i*4,.4,v=38 if i%4!=3 else 33)
    for x in (0,32,64): s.d('crash',x,.55)
    return s.render(.9,2.0)
def solace():
    s=Song(66,64,4); s.bar=4; ch=base(s,'Eb|Bb/D|Cm|Gm|Ab|Eb/G|Fm7|Bb|Eb|G7|Cm|Eb7|Ab|Abm|Eb Bb|Eb',4)
    m='G4:1 Bb4:1 Eb5:1.5 D5:.5|D5:1 Bb4:1 F4:2|Eb5:1 D5:.5 C5:.5 G4:2|Bb4:3 D5:1|C5:1 Eb5:1 Ab5:1.5 G5:.5|G5:1 Eb5:1 Bb4:2|Ab4:1 C5:1 F5:1 Eb5:1|D5:4|G5:1.5 F5:.5 Eb5:1 Bb4:1|B4:1 D5:1 G5:1.5 F5:.5|Eb5:2 C5:1 G5:1|Bb5:1 G5:1 Eb5:1 Db5:1|C5:1 Eb5:1 Ab5:1 C6:1|B5:1 Ab5:1 Eb5:2|G5:1 Bb5:1 Ab5:1 D5:1|Eb5:4'
    s.mel(m,'piano',0,.75,0,0,.4); s.mel('|'.join(m.split('|')[8:]),'strings',32,.26,-.2); arp(s,ch,'piano',46,.26,.5,[0,1,2,3,2,1,2,1],-.15); pads(s,ch,'pad',51,.12); bass(s,ch,'piano',34,.4)
    return s.render(1.2,2.6)

def town2():
    s=Song(102,64); s.bar=4; ch=base(s,'G|Em|C|D|G|Em|Am|D|C|G/B|Am|Bm|C|D|G|G',4)
    m='B4:1 D5:1 G5:1.5 A5:.5|G5:1 E5:1 B4:2|C5:1 E5:1 G5:1 E5:1|F#5:1.5 E5:.5 D5:2|B4:1 D5:1 G5:1.5 B5:.5|B5:1 G5:1 E5:2|C5:1 E5:1 A5:1 G5:1|F#5:3 D5:1|E5:1.5 G5:.5 C6:1 B5:1|B5:1 G5:1 D5:2|C5:1 E5:1 A5:1.5 G5:.5|F#5:1 D5:1 B4:2|E5:1 G5:1 C6:1 A5:1|A5:1 F#5:1 D5:1 F#5:1|G5:4|R:4'
    s.mel(m,'flute',0,.55,-.1); s.mel('|'.join(m.split('|')[8:]),'oboe',32,.34,.2,-12); s.mel(m,'harp',0,.22,.25)
    arp(s,ch,'harp',55,.2,.5,[0,2,1,2],-.25); bass(s,ch,'pizz',43,.55,[(0,1,0),(2,1,7)]); pads(s,ch,'strings',55,.07)
    drums(s,16,4,[('tri',0,.6),('hat',1,.25),('hat',3,.25)]); return s.render(.8,1.6)
def town3():
    s=Song(94,96); s.bar=3; ch=base(s,'|'.join(['Em|Em|D|D|C|G|Am|B7|Em|G|D|A|C|D|Em|Em']*2),3)
    m='E5:1 G5:1 B5:1|A5:1.5 G5:.5 E5:1|F#5:1 A5:1 D6:1|A5:2 F#5:1|G5:1 E5:1 C5:1|D5:1 B4:1 G4:1|C5:1 E5:1 A5:1|F#5:2 D#5:1|E5:1 G5:1 B5:1|D6:1.5 B5:.5 G5:1|A5:1 F#5:1 D5:1|E5:1 C#5:1 A4:1|E5:1 G5:1 C6:1|B5:1 A5:1 F#5:1|E5:3|R:3'
    s.mel(m,'oboe',0,.52,-.1); s.mel(m,'strings',48,.42,.1); s.mel(m,'celesta',48,.26,.3); arp(s,ch,'harp',52,.22,.5,[0,1,2,3,2,1],-.2); pads(s,ch,'pad',50,.12); bass(s,ch,'bass',36,.26)
    return s.render(1.1,2.3)
def dungeon2():
    s=Song(84,64); s.bar=4; ch=base(s,'Am|Bb|Am|Bb|Dm|Am|F|E|Am|Bb|Gm|Dm|F|Dm|E|E7',4)
    m='E5:2 F5:1 E5:1|D5:1.5 F5:.5 Bb4:2|C5:1 E5:1 A5:2|Bb5:2 F5:2|A5:1 F5:1 D5:2|E5:2 C5:1 A4:1|A4:1 C5:1 F5:1 A5:1|G#5:4|A5:1 E5:1 C5:2|D5:1 F5:1 Bb5:2|Bb5:1 G5:1 D5:2|F5:2 D5:1 A4:1|C5:1 F5:1 A5:1 C6:1|D6:1 A5:1 F5:2|E5:1 G#5:1 B5:2|D6:1 B5:1 G#5:2'
    s.mel(m,'oboe',0,.36,.1,-12,.5); s.mel('|'.join(m.split('|')[8:]),'strings',32,.3,-.2); pads(s,ch,'pad',45,.17); arp(s,ch,'pizz',45,.32,.5,[0,0,1,0,2,0,1,0],-.2,.4); bass(s,ch,'strings',28,.34)
    for i in range(16): s.d('tom',i*4,.4); s.d('tom',i*4+1.5,.2); s.d('timp',i*4+3,.22,v=33)
    return s.render(1.3,2.8)
def dungeon3():
    s=Song(78,64); s.bar=4; ch=base(s,'Fm|Db|Bbm|C|Fm|Ab|Gb|C|Db|Eb|Fm|Db|Bbm|Fm|Gb|C7',4)
    m='C5:1.5 F5:.5 Ab5:2|F5:1 Db5:1 Ab4:2|Bb4:1 Db5:1 F5:1.5 Db5:.5|E5:3 C5:1|C5:1.5 F5:.5 Ab5:1 C6:1|C6:1 Ab5:1 Eb5:2|Gb5:1 Bb5:1 Db6:2|C6:2 G5:1 E5:1|F5:1 Ab5:1 Db6:1.5 C6:.5|Bb5:1 G5:1 Eb5:2|F5:1 Ab5:1 C6:2|Db6:1 Ab5:1 F5:2|Bb5:1 Db6:1 F6:2|C6:1 Ab5:1 F5:2|Gb5:1 Bb5:1 Db6:1 Bb5:1|G5:2 E5:2'
    s.mel(m,'strings',0,.48,-.1,0,.4); s.mel('|'.join(m.split('|')[8:]),'horn',32,.4,.2,-12); s.mel('|'.join(m.split('|')[8:]),'choir',32,.26); pads(s,ch,'organ',46,.09,3,0,.4); arp(s,ch,'strings',53,.1,.5,[0,1,2,1],.3); bass(s,ch,'bass',29,.44,[(0,1.5,0),(1.5,.5,0),(2,2,0)])
    for i in range(16): s.d('timp',i*4,.42,v=41); s.d('timp',i*4+1.5,.22,v=41); s.d('snare',i*4+3,.1); s.d('snare',i*4+3.5,.08)
    return s.render(1.3,2.8)

# --- 環境音(BGS)。同じ長さで折り返すので継ぎ目が出ない
def _bgs(sec,f):
    n=int(sec*SR); tl=int(1.5*SR); y=np.stack([f(n+tl,i) for i in (0,1)],1); w=np.linspace(0,1,tl)[:,None]
    y[:tl]*=np.sqrt(w); y[n:]*=np.sqrt(1-w); return y/np.abs(y).max()*.7
def _slow(n,p,lo,hi,s):
    t=np.arange(n)/SR; return lo+(hi-lo)*(.5+.25*np.sin(2*np.pi*t/p+s)+.25*np.sin(2*np.pi*t/(p*.61)+s*2))
def wind(): return _bgs(20,lambda n,i: noise(n,140,700)*_slow(n,10,.15,1,i)+noise(n,700,1500)*_slow(n,6.7,0,.35,i+1))
def river(): return _bgs(20,lambda n,i: noise(n,250,1600)*_slow(n,5,.6,.9,i)+noise(n,1500,5000)*_slow(n,3.3,.15,.4,i))
def darkness(): return _bgs(20,lambda n,i: noise(n,30,130)*_slow(n,10,.4,1.,i)*2+np.sin(2*np.pi*(55+i*.3)*np.arange(n)/SR)*.35*_slow(n,6.7,.2,1,i))
def drips():
    g=np.random.default_rng(5); ev=[(t,g.uniform(900,2100),g.uniform(.25,1),g.uniform(.2,.8)) for t in np.sort(g.uniform(.2,18.5,16))]
    def f(n,i):
        x=noise(n,60,300)*.05
        for t,fr,a,p in ev:
            for k in range(4):
                s=int((t+k*.23)*SR); m=int(.16*SR); u=np.arange(m)/SR
                if s+m<n: x[s:s+m]+=np.sin(2*np.pi*(fr*u+fr*1.6*u*u))*np.exp(-u*38)*a*.42**k*(p if i else 1-p)
        return x
    return _bgs(20,f)
def night():
    def f(n,i):
        t=np.arange(n)/SR; x=noise(n,200,600)*.06*_slow(n,10,.3,1,i)
        for fr,per,d in ((4300,1.0,i*.0+.0),(3850,1.25,.4),(4650,2.0,.9)):
            g=((t+d)%per); x+=np.sin(2*np.pi*fr*t)*(g<.32)*np.sin(np.pi*np.clip(g/.32,0,1))*(.5+.5*np.sign(np.sin(2*np.pi*31*t)))*(.05 if (fr>4200)==bool(i) else .02)
        return x
    return _bgs(20,f)
def quake(): return _bgs(8,lambda n,i: noise(n,25,160)*_slow(n,2,.5,1,i))
BGS=dict(wind=(wind,20),river=(river,20),darkness=(darkness,20),drips=(drips,20),night=(night,20),quake=(quake,8))

# --- 短い曲(ME)
def me_victory():
    s=Song(140,12,2.5); s.bar=12; m='G4:.5 G4:.5 G4:.5 C5:1.5 Ab4:1 Bb4:1 C5:.5 Bb4:.5 C5:6'
    for i,(t,g) in enumerate(((0,.6),(4,.35),(-5,.35))): s.mel(m,'brass',0,g,(i-1)*.3,t if t!=4 else 3)
    for c,b,w in (('C',0,3),('Ab',3,1),('Bb',4,1),('C',6,6)): [s.n('strings',x,b,w,.16,0,.3) for x in voice(chord(c)[1],55,3)]
    for b in (0,.5,1,1.5,3,4,6): s.d('timp',b,.5,v=36)
    s.d('crash',6,.5); return s.render(.9,1.8)
def me_fanfare():
    s=Song(132,5,2); s.bar=5; s.mel('C5:.5 E5:.5 G5:.5 C6:.5 B5:.5 C6:2.5','brass',0,.55); s.mel('E4:.5 G4:.5 C5:.5 E5:.5 D5:.5 E5:2.5','horn',0,.5); s.mel('C6:.5 E6:.5 G6:.5 C7:.5 B6:.5 C7:2.5','celesta',0,.35); s.d('timp',2.5,.5,v=36); return s.render(.9,1.7)
def me_inn():
    s=Song(84,8,2.5); s.bar=8; s.mel('G5:1 E5:1 C5:1 D5:.5 E5:.5 G5:1 C5:3','celesta',0,.6,0,0,.6)
    for c,b,w in (('C',0,2),('Am',2,2),('F G',4,1),('C',5,3)): [s.n('pad',x,b,w,.2,0,.4) for x in voice(chord(c.split()[0])[1],53,3)]
    return s.render(1.3,2.6)
def me_gameover():
    s=Song(60,8,3); s.bar=8; s.mel('Eb5:1 D5:1 C5:1.5 Bb4:.5 Ab4:1 G4:3','strings',0,.6,0,0,.5); s.mel('G4:1 F4:1 Eb4:1.5 D4:.5 C4:1 B3:3','horn',0,.4,.2,0,.5)
    for c,b,w in (('Cm',0,2),('Ab',2,2),('Fm',4,1),('G',5,3)): [s.n('pad',x,b,w,.25,0,.4) for x in voice(chord(c)[1],46,3)]
    s.d('timp',0,.5,v=36); s.d('timp',5,.5,v=31); return s.render(1.3,2.8)
LOOPS=dict(title=(title,76,96),ending=(ending,84,96),town=(town,112,96),town2=(town2,102,64),town3=(town3,94,96),dungeon2=(dungeon2,84,64),dungeon3=(dungeon3,78,64),memory=(memory,80,72),castle=(castle,88,64),field=(field,126,128),field2=(field2,98,64),dungeon=(dungeon,70,64),abyss=(abyss,58,48),battle=(battle,164,128),boss=(boss,152,128),lastboss=(lastboss,142,96),solace=(solace,66,64))
MES=dict(victory=me_victory,fanfare=me_fanfare,inn=me_inn,gameover=me_gameover)
