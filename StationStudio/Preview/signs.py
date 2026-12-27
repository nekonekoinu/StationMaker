# Draws the sign atlas (2048 x 2048). Usage: python signs.py out.raw out.png
import sys, math
from PIL import Image, ImageDraw, ImageFont
W=2048; im=Image.new("RGB",(W,W),(40,44,50)); d=ImageDraw.Draw(im)
B="C:/Windows/Fonts/YuGothB.ttc"; F=lambda s: ImageFont.truetype(B,s)
NAVY=(18,38,66); WHITE=(245,246,244); YEL=(250,205,20); INK=(28,30,34); GREEN=(0,132,90); BLUE=(20,96,170)
def train(x,y,s,c,bg):   # front view pictogram, s = height
    w=s*.72; d.rounded_rectangle((x,y,x+w,y+s*.82),s*.14,fill=c)
    d.rounded_rectangle((x+w*.14,y+s*.14,x+w*.86,y+s*.42),s*.05,fill=bg); d.rounded_rectangle((x+w*.3,y+s*.045,x+w*.7,y+s*.095),s*.02,fill=bg)
    for k in (.24,.76): d.ellipse((x+w*k-s*.055,y+s*.56,x+w*k+s*.055,y+s*.67),fill=bg)
    d.line((x+w*.28,y+s*.84,x+w*.08,y+s),fill=c,width=int(s*.07)); d.line((x+w*.72,y+s*.84,x+w*.92,y+s),fill=c,width=int(s*.07))
def text(x,y,t,s,c,a="lm"): d.text((x,y),t,font=F(s),fill=c,anchor=a)
def arrow(cx,cy,s,c,ang):
    p=[(0,-.5),(.42,-.05),(.2,-.05),(.2,.5),(-.2,.5),(-.2,-.05),(-.42,-.05)]; r=math.radians(ang)
    d.polygon([(cx+s*(a*math.cos(r)-b*math.sin(r)),cy+s*(a*math.sin(r)+b*math.cos(r))) for a,b in p],fill=c)
# station
d.rectangle((0,0,2047,255),fill=NAVY); train(560,44,168,WHITE,NAVY); text(750,132,"駅",170,WHITE); text(985,132,"STATION",140,WHITE)
# platforms
for i,(n,c) in enumerate((("1",GREEN),("2",BLUE))):
    x=i*1024; d.rectangle((x,256,x+1023,511),fill=INK); d.rounded_rectangle((x+40,290,x+216,478),22,fill=c); text(x+128,388,n,170,WHITE,"mm")
    text(x+250,356,"番線",96,WHITE); text(x+252,456,"Platform "+n,52,(205,208,210)); train(x+600,300,150,WHITE,INK); arrow(x+880,384,150,WHITE,180)
# exit / gates
d.rectangle((0,512,1023,767),fill=YEL); arrow(140,640,150,INK,0); text(270,612,"出口",120,INK); text(275,722,"Exit",56,INK); 
d.rounded_rectangle((640,548,980,732),18,outline=INK,width=8); text(810,612,"改札",80,INK,"mm"); text(810,690,"Gates",48,INK,"mm")
d.rectangle((1024,512,2047,767),fill=INK); train(1070,556,160,WHITE,INK); text(1240,612,"改札口",110,WHITE); text(1244,716,"Ticket gates",56,(205,208,210)); arrow(1900,640,150,YEL,0)
# vending machine front
d.rectangle((0,768,639,1791),fill=(214,34,44)); d.rounded_rectangle((26,800,613,1400),14,fill=(236,240,242))
cols=[(196,30,40),(30,110,60),(240,170,30),(40,90,170),(90,50,30),(240,240,240),(20,20,22),(120,180,60)]
for r in range(4):
    y=826+r*144; d.rectangle((40,y+112,600,y+122),fill=(150,155,160))
    for k in range(9):
        c=cols[(k*3+r*5)%8]; x=54+k*61; d.rounded_rectangle((x,y+14,x+38,y+110),9,fill=c); d.rectangle((x+12,y,x+26,y+18),fill=(225,225,225)); d.rectangle((x+4,y+46,x+34,y+72),fill=(250,250,248))
        d.rectangle((x+2,y+124,x+36,y+134),fill=(60,150,220) if r<2 else (214,40,40))
d.rounded_rectangle((420,1430,600,1590),10,fill=(30,32,36)); d.rectangle((440,1450,580,1490),fill=(90,230,160)); d.rounded_rectangle((470,1520,550,1570),6,fill=(120,124,128))
text(46,1500,"DRINK",84,WHITE); d.rounded_rectangle((60,1630,580,1750),12,fill=(36,38,42)); d.rectangle((80,1650,560,1690),fill=(70,74,80))
# posters: a generated landscape, and a network map
import random; random.seed(4)
for y in range(1024):
    t=y/1023; d.line((640,768+y,1343,768+y),fill=(int(250-120*t),int(205-60*t),int(160+40*t)))
d.ellipse((1080,880,1220,1020),fill=(255,246,220))
for l in range(5):
    base=1210+l*95; pts=[(640,1791)]; ph=random.random()*9
    for x in range(0,705,8): pts.append((640+x, base+44*math.sin(x/95+ph)+26*math.sin(x/37+ph*2)))
    pts.append((1343,1791)); k=l/4; d.polygon(pts,fill=(int(96-70*k),int(120-62*k),int(150-84*k)))
text(992,1700,"季節をめぐる旅",74,WHITE,"mm"); text(992,1764,"TRAVEL BY TRAIN",34,WHITE,"mm")
d.rectangle((1344,768,2047,1791),fill=(248,248,246)); d.rectangle((1344,768,2047,868),fill=NAVY); text(1376,820,"路線図  Route map",50,WHITE)
for j,c in enumerate((GREEN,BLUE,(214,60,50),(236,150,20))):
    pts=[(1390,960+j*170),(1540+j*20,960+j*170),(1660,1080+j*110),(1840-j*30,1080+j*110),(2000,980+j*200)]; d.line(pts,fill=c,width=16,joint="curve")
    for a,b in zip(pts,pts[1:]):
        for t in (.0,.33,.66,1): x=a[0]+(b[0]-a[0])*t; y=a[1]+(b[1]-a[1])*t; d.ellipse((x-13,y-13,x+13,y+13),fill=(255,255,255),outline=INK,width=4)
for k in range(5): d.rectangle((1390,1660+k*22,1390+random.randint(300,600),1670+k*22),fill=(180,184,188))
# clock 10:09
d.rectangle((0,1792,255,2047),fill=INK); d.ellipse((4,1796,251,2043),fill=(250,250,248))
for k in range(60):
    a=math.radians(k*6); r0=94 if k%5==0 else 106; d.line((128+r0*math.sin(a),1920-r0*math.cos(a),128+114*math.sin(a),1920-114*math.cos(a)),fill=INK,width=8 if k%5==0 else 2)
for a,l,w in ((304.5,62,14),(54,94,9)): a=math.radians(a); d.line((128-14*math.sin(a),1920+14*math.cos(a),128+l*math.sin(a),1920-l*math.cos(a)),fill=INK,width=w)
d.ellipse((118,1910,138,1930),fill=INK)
# no entry, lift
d.rectangle((256,1792,511,2047),fill=WHITE); d.ellipse((276,1812,491,2027),fill=(206,24,34)); d.rectangle((306,1900,461,1940),fill=WHITE)
d.rectangle((512,1792,767,2047),fill=BLUE); d.rounded_rectangle((552,1870,728,2024),8,outline=WHITE,width=10)
for x in (590,640,690): d.ellipse((x-13,1890,x+13,1916),fill=WHITE); d.rounded_rectangle((x-17,1920,x+17,2006),8,fill=WHITE)
# ticket machine front and kiosk sign
d.rectangle((768,1792,1023,2047),fill=(228,232,234)); d.rectangle((780,1804,1011,1836),fill=GREEN); text(896,1821,"きっぷ Tickets",26,WHITE,"mm")
for r in range(3):
    for k in range(4): d.rounded_rectangle((782+k*58,1846+r*44,832+k*58,1882+r*44),6,fill=[(20,96,170),(250,205,20),(0,132,90)][r]); 
d.rounded_rectangle((784,1984,900,2036),6,fill=(60,64,70)); d.rounded_rectangle((916,1984,1008,2036),6,fill=(250,205,20))
d.rectangle((1024,1792,2047,1919),fill=(238,236,228)); d.rectangle((1024,1900,2047,1919),fill=GREEN); text(1536,1846,"売店  KIOSK",84,(0,96,66),"mm")
d.polygon([(585,1856),(608,1816),(631,1856)],fill=WHITE); d.polygon([(649,1816),(695,1816),(672,1856)],fill=WHITE)
open(sys.argv[1],"wb").write(im.tobytes()); im.save(sys.argv[2])
