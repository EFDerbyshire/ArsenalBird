# Looks for a fan (Paths.Fan) in which no two touch, whatever order and lag they leave in. python3 check/ways/fan.py
import numpy as np, itertools
B=[l.split(';') for l in open('art/bays.txt') if l[0]!='#']; P=np.array([[float(v) for v in b[2:]] for b in B]); P=P[P[:,0]>0]
dt=.05; T=np.arange(0,12.55,dt); ss=lambda a,b,t:(lambda s:s*s*(3-2*s))(np.clip((t-a)/(b-a),0,1))
drop=np.c_[-np.minimum(9,6*T),np.where(T<3.2,-14*np.sin(np.pi*T/3.2),8.2*(np.minimum(T,6.5)-3.2))]
by=ss(4.3,5.5,T)*(1-ss(11,12.5,T))/6.8
over=np.radians(180*(1-ss(2.7,4.1,T))); w0=np.where(T<1.7,1.6,3.4);h0=np.where(T<1.7,1.6,.95);W=abs(np.cos(over))*w0+abs(np.sin(over))*h0;H=abs(np.sin(over))*w0+abs(np.cos(over))*h0
def paths(f):
    q=np.array([f(i) for i in range(40)]); v=by[None,:,None]*q[:,None,:]; v[:,:,1:]+=drop; return P[:,None,:]+np.cumsum(v,1)*dt
def test(f):
    A=paths(f); n=len(T); worst=(99,); take=(999,)
    for L in list(range(2,20))+list(range(20,160,5)):   # steps of .05 s between two
        at=np.maximum(np.arange(n)-L,0); D=abs(A[:,None]-A[None][:,:,at]); g=np.maximum(np.maximum(D[...,0]-W-W[at],D[...,1]-H-H[at]),D[...,2]-9.2); m=g.min(2)
        i,j=np.indices((40,40)); same=i//20==j//20; bad=(i==j)|(same&(abs(i-j)==1)&(L<17))|(same&(L<7)); m[bad]=99
        k=np.unravel_index(m.argmin(),m.shape)
        if m[k]<worst[0]: worst=(round(m[k],1),k,L*dt)
        d=np.linalg.norm(A[:,None,-1]-A[None][:,:,at[-1]],axis=-1); d[bad]=999; k=np.unravel_index(d.argmin(),d.shape)
        if d[k]<take[0]: take=(round(d[k],1),k,L*dt)
    return worst,take
if __name__=='__main__':
    R=[]
    for k,c,v,n,l in itertools.product((3,5,7),(0,10),(0,15,30),(2,4),(0,40)):
        f=lambda i:(k*(i+1)+c*(i//20),-v*(i%n),l*((i//n)%3-1)); w,t=test(f); R.append((w[0],t[0],k,c,v,n,l,w,t))
    R.sort(key=lambda r:-min(r[0],1.5)*100-r[1]); [print(r) for r in R[:12]]
