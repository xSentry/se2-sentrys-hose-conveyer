"""Dedicated wear, stamped recesses and hardware for the heavy cradle castings."""
import cv2
import numpy as np
from pathlib import Path

def build():
    dest=Path(__file__).resolve().parents[1]/"mods/Sentry's Hose Conveyer/Assets"
    rng=np.random.default_rng(413)
    for left,top,w in [(2112,1024,288),(3200,1536,256),(3968,1024,128)]:
        y,x=np.mgrid[:512,:w].astype('f')
        u=x-w/2
        grain=rng.normal(size=x.shape).astype('f')
        mottled=cv2.resize(rng.standard_normal((33,17)).astype('f'),(w,512),interpolation=cv2.INTER_CUBIC)
        scratch=np.zeros_like(x)
        for _ in range(165):
            i,j=rng.integers([0,0],[w,512])
            cv2.line(scratch,(i,j),(i+int(rng.normal(6,7)),j+int(rng.normal(-3,6))),1.,1)
        def box(a,b,rx,ry,r=3):
            p,q=abs(a)-rx+r,abs(b)-ry+r
            return np.clip(.5+r-np.hypot(np.maximum(0,p),np.maximum(0,q))-np.minimum(np.maximum(p,q),0),0,1)
        def blur(v,s=1.5):return cv2.GaussianBlur(np.float32(v),(0,0),s)
        color=np.zeros((*x.shape,3),np.float32)+[227,161,31]
        rough=grain*8+146+mottled*12
        h=grain*.07+mottled*.11
        metal=np.zeros_like(x)+16
        ao=np.full_like(x,250)
        def stamp(mask,paint,depth,met=15,gloss=150):
            nonlocal color,h,metal,rough,ao
            m=blur(mask,.6)
            color=color*(1-m[...,None])+np.array(paint)*m[...,None]
            h+=blur(m)*depth
            metal+=m*(met-metal)
            rough+=m*(gloss-rough+grain*6+mottled*8)
            ao-=np.clip(blur(m,4)-m,0,1)*74
        black=(31,34,37)
        steel=(153,158,161)
        def stud(a,b,r):
            d=np.hypot(a,b)
            stamp(d<r+4,black,-3)
            stamp(d<r,steel,4,207,95)
            stamp(np.maximum(abs(a),abs(a)*.5+abs(b)*.866)<r*.48,(21,23,26),-3)
        if left==3968:
            # One long load-bearing grip lug. The metal flange sits against the
            # connector face, with rubbed paint along each outside shoulder.
            v=y-256
            stamp(box(u,v-162,210,39,7),(54,55,57),-1.6,108,149)
            stamp(box(u,v-137,210,8,2),steel,2.1,197,92)
            stamp(box(u,v+158,210,4,2),(151,96,23),-1.2)
            stamp(box(u,v+158,210,1,1),(255,197,56),.7)
            a=u*2.18
            stamp(box(a,v+13,42,100,28),(168,104,19),-2.8)
            stamp(box(a,v+13,37,95,24),(242,176,49),1.6)
            stamp(box(a,v+13,30,87,20),(210,139,23),-1.3)
            for i in (-1,0,1):
                stamp(box(a,v-a*.36+12+i*25,22,6,3),(114,79,34),-3)
            stud(a,v-52,11)
            contact=abs(abs(u)-46)*2.18
            exposed=np.clip((11-contact)/11,0,1)*np.clip(.26+mottled*.5+grain*.19,0,1)
            color=color*(1-exposed[...,None])+exposed[...,None]*np.float32(steel)
            metal+=exposed*(199-metal)
            rough-=exposed*56
        elif top==1024:
            # Front bumper insert, pivot casting and tread on the upper shoe.
            # Retainer inserts are separate geometry. Leave clean enamel
            # underneath and limit steel exposure to the lips of the casting.
            for cy,ry in ((89,44),(256,56)):
                v=y-cy
                lip=box(u,v,103,ry,18)-box(u,v,97,ry-6,16)
                stamp(lip*.4,(178,110,15),-.55)
                line=box(u,v,96,ry-7,16)-box(u,v,94,ry-9,15)
                stamp(line*.55,(252,198,66),.7)
            # Inspection marks and a machined witness line on both cheeks.
            for side in (-1,1):
                for i in range(-2,3):
                    stamp(box(u-side*(61+i*8),y-256,1,6 if i==0 else 3,1),steel,.4,165)
            v=y-423
            stamp(box(u,v,80,52,10),(102,71,26),-3)
            stamp(box(u,v,75,47,8),black,1)
            for i in range(-2,3):
                stamp(box(u,v-17*i,63,5,4),(86,87,84),3,64)
        else:
            # Recessed, ribbed side panel in the longer leg of the forging.
            v=y-256
            stamp(box(u,v,34,176,17),(143,93,26),-3)
            stamp(box(u,v,29,170,14),(215,145,30),1.8)
            for i in range(-2,3):
                stamp(box(u,v+u*.44-i*40,24,6,5),(117,76,19),-2)
            stud(u,abs(v)-135,12)
        # Exposed steel clusters on raised edges and high-contact areas.
        dy,dx=np.gradient(h)
        rim=np.maximum(0,cv2.dilate(h,np.ones((7,7),np.uint8))-h)
        wear=np.clip((rim*.5+scratch*.87)*np.maximum(0,grain*.54+mottled*.46-.1),0,1)
        color+=(grain*4+mottled*7+scratch*17-np.minimum(rim,2)*10)[...,None]
        color=color*(1-wear[...,None])+wear[...,None]*np.array([168,163,149])
        metal+=wear*(205-metal)
        rough-=wear*36
        n=np.stack((-dx,dy,np.ones_like(h)),axis=2)
        n/=np.linalg.norm(n,axis=2)[...,None]
        for name,value in [('albedo',color),('metal',metal),('roughness',rough),('normal',127.5+127.5*n),('ao',ao)]:
            path=dest/f'SentryFinish_{name}.png'
            image=cv2.imread(str(path),cv2.IMREAD_UNCHANGED)
            image[top:top+512,left:left+w]=np.clip(value if value.ndim==2 else value[:,:,::-1],0,255).astype('uint8')
            assert cv2.imwrite(str(path),image,[cv2.IMWRITE_PNG_COMPRESSION,2])
if __name__=='__main__':build()
