# Original deterministic procedural panoramas. No third-party images.
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
W,H=4096,2048
out=Path(__file__).parent/'client-src'/'SkyPresets'
out.mkdir(exist_ok=True)
lon=np.linspace(0,2*np.pi,W,endpoint=False,dtype=np.float32)[None,:]
lat=np.linspace(np.pi/2,-np.pi/2,H,dtype=np.float32)[:,None]
x=np.cos(lat)*np.cos(lon); y=np.sin(lat)+np.zeros_like(x); z=np.cos(lat)*np.sin(lon)
def noise(seed):
    rng=np.random.default_rng(seed)
    f=np.zeros_like(x)
    for freq,amp in [(2,.36),(4,.27),(8,.19),(16,.11),(32,.06),(64,.03)]:
        for _ in range(4):
            a,b,c=rng.normal(size=3); n=np.sqrt(a*a+b*b+c*c)
            f+=amp*.25*np.sin(freq*(a*x+b*y+c*z)/n+rng.uniform(0,6.28))
    return np.clip(.5+f,0,1)
def make(i,colors,tilt,mode):
    rng=np.random.default_rng(170+i)
    n=noise(80+i); m=noise(190+i)
    axis=y*np.cos(tilt)+z*np.sin(tilt)
    cloud=np.maximum(0,(n-.18)*2.5)**1.15
    band=np.exp(-((axis+.12*(m-.5))/(.23 if mode=='milky' else .49))**2)
    density=cloud*(.32+.68*band)
    if mode=='space': density*=.17
    if mode=='aurora':
        curtain=np.exp(-((y-.25-.09*np.sin(3*lon)-.045*np.sin(9*lon))/.095)**2)
        density=curtain*(.55+1.1*n)*( .6+.4*np.sin(15*lon+4*m)**2)
    dark=(.2+.8*np.maximum(0,m-.25))*density
    a,b,c=(np.array(v,dtype=np.float32) for v in colors)
    rgb=np.array([3,5,13],dtype=np.float32)+density[:,:,None]*a+dark[:,:,None]*b+((density**2)*np.clip((m-.35)*2,0,1))[:,:,None]*c
    if mode=='milky':
        dust=np.exp(-((axis+.028*np.sin(5*lon))/.033)**2)*(.35+.65*n)
        rgb*=1-.62*dust[:,:,None]
    rgb=(255*np.power(np.clip(rgb/255,0,1),.82)).astype(np.uint8)
    img=Image.fromarray(rgb,'RGB')
    stars=Image.new('RGB',(W,H)); d=ImageDraw.Draw(stars)
    for _ in range(38000 if mode!='space' else 24000):
        xx=int(rng.uniform(0,W)); yy=int((.5-np.arcsin(rng.uniform(-1,1))/np.pi)*H)
        lum=int(40+210*rng.random()**4)
        color=(lum,min(255,int(lum*.94)),min(255,int(lum*1.08)))
        d.point((xx,yy),fill=color)
        if lum>229 and rng.random()<.22:
            d.line((xx-1,yy,xx+1,yy),fill=tuple(int(c*.55) for c in color))
            d.line((xx,yy-1,xx,yy+1),fill=tuple(int(c*.55) for c in color))
            d.point((xx,yy),fill=color)
    from PIL import ImageChops
    img=ImageChops.add(img,stars)
    img.save(out/f'{i}.jpg',quality=93,subsampling=0)
    print(i,img.size)
presets=[
    ([(75,22,139),(110,40,120),(150,75,170)],.8,'galaxy'),
    ([(9,63,128),(25,98,135),(80,158,155)],-.55,'galaxy'),
    ([(88,86,117),(95,73,40),(130,125,112)],1.0,'milky'),
    ([(128,20,32),(100,28,70),(180,74,40)],.4,'galaxy'),
    ([(28,40,83),(18,50,110),(85,90,125)],-.1,'space'),
    ([(4,130,79),(26,78,130),(38,110,80)],0,'aurora')
]
for i,(colors,tilt,mode) in enumerate(presets,1): make(i,colors,tilt,mode)

# Preserve the downloaded, unmodified NASA SVS 2012 star map, if present.
from shutil import copyfile
nasa=Path(__file__).parent/'nasa-starmap-original.jpg'
if nasa.is_file(): copyfile(nasa,out/'7.jpg')
