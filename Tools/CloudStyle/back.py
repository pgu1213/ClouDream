import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from flight import *
L=sea2(np.random.default_rng(12),-2,130,6.2,.75,20)
L+=[(-9,46,-.4,1.75,.12,0,0,1.0),(30,66,-.4,1.9,2.9,0,1,1),(12,112,-.5,2.4,3.5,0,2,1),(7.6,21,6.1,.80,.15,1,0,1),(-13,24,9.2,.62,-.2,1,1,1),(20,44,15,1.0,.1,1,2,1)]
C=dict(pos=(0,-4,5.2),tan=.6,shift=0,pitch=-3)
for t,az in(("D1",95),("D4",100),("A6",112)):
    c=render(t,C,L,1920,1080,2,dict(fogd=120.,foga=.80,sunaz=az+ (180 if False else 180)-0)); save(c,f"{out}_{t}.png")
