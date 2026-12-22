"""Generate original tileable PBR channels for the reel, ferrule and rubber bellows."""
import numpy as np, cv2
from pathlib import Path
out=Path(__file__).resolve().parents[1]/"mods/Sentry's Hose Conveyer/Assets"
rng=np.random.default_rng(83241)
W,H=4096,512
y,x=np.mgrid[:H,:W].astype('f')
def noise(s):
    v=rng.standard_normal((H//s,W//s),dtype='f')
    return cv2.resize(v,(W,H),interpolation=cv2.INTER_CUBIC)
def byte(a):return np.clip(a,0,255).astype('uint8')
def box(u,v,w,h,r=0):
    a,b=abs(u)-w+r,abs(v)-h+r
    return np.clip(.5+r-np.hypot(np.maximum(a,0),np.maximum(b,0))-np.minimum(np.maximum(a,b),0),0,1)
maps={k:[] for k in ('albedo','metal','roughness','normal','ao')}
for row,(rgb,metal,rough) in enumerate([
    ((226,160,29),16,122),((65,67,70),96,134),((29,31,34),0,189),((176,178,180),205,96),
    ((139,144,148),194,103),((229,164,34),14,115),((39,42,45),0,163),((90,93,95),131,126)]):
    grain=noise(1)
    blot=noise(64)*.6+noise(16)*.35+noise(4)*.26
    scuff=np.zeros_like(x)
    for _ in range(470):
        u,v=rng.integers([0,0],[W,H]);a=rng.normal(0,.37);l=rng.exponential(17)+2
        cv2.line(scuff,(u,v),(int(u+l*np.cos(a)),int(v+l*np.sin(a))),float(rng.uniform(.25,1)),1)
    scuff=cv2.GaussianBlur(scuff,(3,3),.55)
    u=x%512-256
    v=y-256
    h=grain*.034+noise(3)*.06+blot*.08
    chip=np.maximum(0,scuff-.31)*1.5
    groove=np.zeros_like(x)
    inset=np.zeros_like(x)
    if row in (3,4,7):
        h+=noise(1).mean(axis=1)[:,None]*.43+.029*np.sin(y*.85)
    if row in (4,5,7):
        n=8 if row==5 else 16
        u=x%(W/n)-W/(2*n)
        inset=box(u,v,128 if row==5 else 78,92 if row==5 else 128,29)
        groove=box(u,v,W/(2*n),3,0)*0+np.clip(abs(u)-W/(2*n)+4,0,1)
        if row==5:
            groove+=box(abs(u)-183,abs(v)-153,21,20,19)
            groove+=box(abs(u)-184,abs(v)-153,9,9,8)
        else:
            groove+=box(u,abs(v)-174,128,3)
            groove+=box(abs(u)-91,abs(v)-145,12,12,12)
        h-=cv2.GaussianBlur(inset,(23,23),4)*3.2+cv2.GaussianBlur(groove,(11,11),2)*2.6
        edge=cv2.dilate(inset,np.ones((13,13),'uint8'))-inset
        chip+=edge*np.clip(grain*.3+blot*.55-.28,0,1)
    if row in (2,6):
        weave=np.sin(x*.81+y*.47)*np.sin(x*.77-y*.46)
        h+=.034*weave
        chip*=.12
        if row==6:
            h+=np.cos(v*.054)*.19
            groove+=box(u,abs(v)-147,256,5)
    if row==4:
        groove=box(u,abs(v)-119,256,3)
        groove+=box(u,abs(v)-92,256,2)
        inset=box(u,abs(v)-34,74,16,12)
        h=grain*.024+blot*.05-cv2.GaussianBlur(groove+inset,(9,9),2)*2.4
        chip=scuff*.5
        rough=122
    if row==0:
        # Collar quarters: counterbores, inspection grooves, and tiny paint
        # chips at the shoulders, independent of the smaller yellow hardware.
        u=x-3072
        slot=box(abs(u)-512,v,126,60,21)
        seat=box(abs(abs(u)-600)-219,abs(v)-78,77,24,21)
        fast=box(abs(abs(abs(u)-600)-219)-39,abs(v)-78,17,17,17)
        seam=box(u,v,2,205)
        groove=seat*.32+fast*1.6+slot*.28+seam*.77
        groove+=box(u,abs(v)-47,1010,2)*.6
        edge=cv2.dilate(slot+seat,np.ones((9,9),'uint8'))-slot-seat
        chip+=edge*np.clip(grain*.25+blot*.47-.4,0,1)
        h-=cv2.GaussianBlur(slot,(23,23),4)*4+cv2.GaussianBlur(groove,(11,11),2)*3
        h+=noise(2)*.07
        rough=151
        rgb=(225,164,26)
    if row==1:
        # Unwrapped front plate, 650 x 146 mm at design scale.
        u=x-3072
        border=box(u,v,947,186,55)-box(u,v,941,180,51)
        seam=box(abs(u-284)-329,v,4,212)
        groove=border+seam
        for p in (214,400):
            groove+=box(u+p,abs(v)-146,58,12,10)
        groove+=box(u-800,v,43,113,18)
        for t in range(6):groove-=box(u-800,v-30*t+75,34,6,3)*.65
        h-=cv2.GaussianBlur(groove,(11,11),2)*3.1
        rough=151
    if row==5:
        # Dedicated instrument and winch graphics. Atlas x=0..2048 wraps
        # the tunnel, 2048..3072 is a radial projection, the rest are legends.
        ink=np.zeros_like(x)
        cut=np.zeros_like(x)
        yellow=np.zeros_like(x)
        for i in range(16):
            p=i*128+64
            cv2.line(cut,(p-64,0),(p-64,511),1,4)
            cv2.fillConvexPoly(cut,np.int32([(p-53,330),(p+53,330),(p+46,445),(p-46,445)]),.89)
            cv2.fillConvexPoly(ink,np.int32([(p,89),(p-10,115),(p+10,115)]),-.7)
            for u0 in [p-46,p+46]:cv2.circle(cut,(u0,234),6,.87,-1)
            for j in range(5):cv2.line(ink,(p-39+j*15,412),(p-23+j*15,365),.21,4)
        for v0 in [25,270,284,472]:cv2.line(cut,(0,v0),(2047,v0),.9,5)
        for r in [46,53,97,103,158,168,209,225]:
            cv2.circle(cut,(2560,256),r,1,3)
        for i in range(12):
            a=i*np.pi/6
            center=(int(2560+189*np.cos(a)),int(256+189*np.sin(a)))
            cv2.circle(cut,center,12,1,-1)
            cv2.circle(ink,center,8,.35,-1)
            cv2.circle(cut,center,4,1,-1)
            cv2.ellipse(cut,(2560,256),(145,145),i*30,2,28,.76,9)
        def stencil(text,cx,cy,scale):
            font=cv2.FONT_HERSHEY_DUPLEX
            w,h0=cv2.getTextSize(text,font,scale,3)[0]
            cv2.putText(ink,text,(cx-w//2,cy+h0//2),font,scale,.91,3,cv2.LINE_AA)
        stencil('RETRACT',3584,113,5.3)
        for j in range(14):
            p=3138+j*63
            cv2.fillConvexPoly(yellow,np.int32([(p-30,414),(p+3,414),(p+67,294),(p+34,294)]),1)
        groove=cut
        inset=np.zeros_like(x)
        chip=scuff*.5
        h=grain*.058+blot*.18-cv2.GaussianBlur(cut,(11,11),2)*3+ink*.31
        rgb=np.where((x<2048)[:,:,None],np.float32([139,137,132]),np.float32([64,66,69]))
        rgb+=ink[:,:,None]*155+yellow[:,:,None]*np.float32([167,103,-38])
        metal=114
        rough=133
    if row==0:
        # Recessed hex drive inside the enamel rim inserts.
        dx=abs(abs(abs(u)-600)-219)-39
        dy=abs(v)-78
        head=box(dx,dy,13,13,13)
        drive=np.maximum(abs(dx),abs(dy)*.866+abs(dx)*.5)<6.2
        groove+=drive*1.72-head*1.47
        groove+=box(u,abs(v)-52,1010,2)*.28
        # Button face, 464 px square including the chamfer.
        p=x-256
        bevel=box(p,v,211,211,48)-box(p,v,203,203,45)
        rub=box(p,v,196,196,44)-box(p,v,169,169,35)
        groove+=bevel*.51+rub*.12
        h-=cv2.GaussianBlur(bevel+drive*1.1,(9,9),2)*2.1
        chip+=cv2.dilate(bevel,np.ones((9,9),'uint8'))*np.clip(blot*.45+grain*.29-.14,0,.9)
        for t in (-1,1):
            groove+=box(p,v-t*171,61,6,6)*.83
        rough=rough+rub*14
    if row==2:
        # Vent UV island with an inset louver, shadow, bright lower chamfer.
        p=x-3220
        lip=box(p,v,264,175,26)
        hole=box(p,v,240,158,19)
        groove+=(lip-hole)*.9+hole*.61
        h-=cv2.GaussianBlur(hole,(31,31),6)*9
        bars=box(p,abs(v)-66,212,15,8)
        groove-=bars*.49
        edge=box(p,abs(v-12)-66,211,5,4)
        h+=cv2.GaussianBlur(bars,(17,17),3)*6
        rgb=np.array(rgb,dtype='f')+((edge*91+bars*19+box(p,v-170,236,4,4)*84)[:,:,None])
    if row==0:
        rim=(x>2048)
        shoulder=box(x-3072,abs(v)-48,1010,7)
        fleck=np.clip(noise(5)*.49+grain*.14-.59,0,1)
        chip+=shoulder*fleck*1.6
        h+=(grain*.092+noise(2)*.059)*rim
        rough=rough+(grain*14+noise(4)*10)*rim
        # Bright chamfer on the key, scuffed bed on the cradle.
        glow=box(p,v+202,160,6,6)
        bed=box(x-1650,v,350,236,14)
        chip+=bed*np.clip(blot*.5+grain*.19-.12,0,.92)*box(x-1650,abs(v)-166,195,43,11)
        rgb=np.array(rgb,dtype='f')+((glow*45+rim*grain*3.4)[:,:,None])
    if row==2:
        # Compact seal, independently projected along its circumference.
        g=(x<2190)
        shoulder=box(x-1060,v-41,1060,77)
        mold=box(x-1060,abs(v-41)-78,1060,4)
        groove+=mold*.53
        h+=g*(grain*.11+noise(3)*.07)+cv2.GaussianBlur(shoulder,(17,17),3)*3
        rgb+=(shoulder*8+grain*g*2.7)[:,:,None]
        # Matte gasket underneath the switch.
        boot=box(x-2610,v,225,222,39)
        groove+=boot*.7
    if row==3:
        # Ground steel with a recessed socket, bright on the leading bevel.
        p=x-3680
        dist=np.maximum(abs(v),abs(p)*.866+abs(v)*.5)
        step=np.clip((dist-103)/26,0,1)*np.clip((207-dist)/31,0,1)
        area=(x>3300)
        h+=step*6*area
        rgb=np.array(rgb,dtype='f')+((area*(-105+step*62+step*v*.18))[:,:,None])
        rough=rough+area*26
    if row==1:
        # Project the overmold along the handle instead of using a stretched box UV.
        area=x<570
        k=(x-280)%64-32
        siping=box(k+np.abs(v)*.084,v,7,179,6)
        tread=box(x-280,v,232,174,31)
        groove+=area*(siping*tread*.82+box(abs(x-280)-236,v,6,206,6))
        h+=area*(.072*noise(2)-cv2.GaussianBlur(siping*tread,(9,9),2)*3.1)
        rgb=np.array(rgb,dtype='f')+((area*(-10-tread*7+grain*1.6))[:,:,None])
        rough=rough+area*35
    if row==4:
        # Die-turned silver and graphite coupling. Two witness stripes on the clamp.
        p=x%1024-512
        collar=box(p,v+132,511,28,2)
        witness=box(p,v+132,54,23,3)
        face=box(p,v+25,249,51,13)
        key=box(p,v+25,241,43,9)
        inset*=1-face
        groove+=collar*.46+face-key
        etch=np.zeros_like(x)
        for j in range(4):
            center=512+j*1024
            for i in range(-3,4):
                z=center+35*i
                cv2.line(etch,(z-16,248),(z+16,214),.83,13)
            for dx in (-188,188):
                cv2.circle(etch,(center+dx,231),13,.83,-1)
                cv2.circle(etch,(center+dx,231),7,-.2,-1)
        rgb=np.array(rgb,dtype='f')+((-72*face+etch*104-15*collar)[:,:,None])+witness[:,:,None]*np.float32([99,40,-81])
        h-=cv2.GaussianBlur(face+groove,(13,13),2)*2
        rough=rough+face*18+collar*11
    if row==6:
        pitch=(y-49)%139
        bead=box(x-2048,pitch-70,2048,32,1)
        h+=.054*noise(2)+cv2.GaussianBlur(bead,(11,11),2)*.74
        rgb=np.array(rgb,dtype='f')+((grain*2+bead*5+noise(6)*2)[:,:,None])
        rough=151+blot*9
    wear=np.clip(chip,0,1)
    ao=250-np.clip(groove,0,1)*74-inset*12-abs(blot)*3
    al=np.array(rgb,dtype='f')+((grain*4.8+blot*6.6+scuff*26-inset*11-np.minimum(groove,1)*36)[:,:,None])
    al=al*(1-wear[:,:,None])+wear[:,:,None]*np.array([152,151,145],dtype='f')
    h-=scuff*.34
    dy,dx=np.gradient(h)
    normal=np.stack([-dx,dy,np.ones_like(h)],axis=2)
    normal/=np.linalg.norm(normal,axis=2)[:,:,None]
    for key,channel in zip(maps,(al,metal+(210-metal)*wear,rough+grain*7+blot*17+inset*17-scuff*40,127.5+127.5*normal,ao)):
        maps[key].append(byte(channel))
for key,tiles in maps.items():
    img=np.vstack(tiles)
    if img.ndim==3:img=img[:,:,::-1]
    assert cv2.imwrite(str(out/('SentryFinish_'+key+'.png')),img,[cv2.IMWRITE_PNG_COMPRESSION,2])

from shoe_finish import build as build_shoe_finish
build_shoe_finish()

