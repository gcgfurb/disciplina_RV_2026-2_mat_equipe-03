"""CPU mirror of Unity preprocessing and CardSequenceReader. Coordinates: bottom-left XYWH."""
import numpy as np
import cv2
LABELS=['north','west','east','south']
THRESHOLDS=[.5,.6,.7,.75,.8,.85,.9]
ROI=(.1,.35,.8,.3)

def preprocess(rgb):
    h,w=rgb.shape[:2]; r=min(640/w,640/h)
    nw,nh=round(w*r),round(h*r); px,py=(640-nw)//2,(640-nh)//2
    image=np.full((640,640,3),114,np.uint8)
    image[py:py+nh,px:px+nw]=cv2.resize(rgb,(nw,nh),interpolation=cv2.INTER_LINEAR)
    return np.ascontiguousarray(image.transpose(2,0,1)[None],dtype=np.float32)/255,(w,h,r,px,py)

def decode(raw,transform):
    if raw.shape!=(1,8,8400): raise ValueError(f'Expected [1,8,8400], got {raw.shape}')
    w,h,r,px,py=transform; rows=raw[0].T
    cls=rows[:,4:].argmax(1); conf=rows[:,4:].max(1)
    out=[]
    for row,c,s in zip(rows,cls,conf):
        if s<.25 or not np.isfinite(row).all(): continue
        cx,cy,bw,bh=row[:4]
        out.append((int(c),float(s),((cx-bw/2-px)/r/w,1-(cy+bh/2-py)/r/h,bw/r/w,bh/r/h)))
    return out

def iou(a,b):
    ax,ay,aw,ah=a;bx,by,bw,bh=b
    intersection=max(0,min(ax+aw,bx+bw)-max(ax,bx))*max(0,min(ay+ah,by+bh)-max(ay,by))
    return intersection/max(1e-6,aw*ah+bw*bh-intersection)

def sequence(detections,threshold=.75):
    rx,ry,rw,rh=ROI;kept=[]
    for c,score,b in sorted(detections,key=lambda d:-d[1]):
        x,y,w,h=b
        if score<.25 or x>=rx+rw or x+w<=rx or y>=ry+rh or y+h<=ry:continue
        if not any(iou(b,k[2])>.45 for k in kept): kept.append((c,score,b))
    kept.sort(key=lambda d:d[2][0]+d[2][2]/2)
    if not 1<=len(kept)<=3:return None
    for c,score,(x,y,w,h) in kept:
        if score<threshold or w<=0 or h<=0 or x<rx or y<ry or x+w>=rx+rw or y+h>=ry+rh:return None
    for a,b in zip(kept,kept[1:]):
        ax,ay,aw,ah=a[2];bx,by,bw,bh=b[2]
        if ax+aw>=bx or abs(ay+ah/2-by-bh/2)>=min(ah,bh)*.5:return None
    return tuple(d[0] for d in kept)

class Reader:
    def __init__(self,threshold=.75):self.threshold=threshold;self.clear()
    def clear(self):self.last=-float('inf');self.count=0;self.value=None
    def submit(self,detections,now):
        value=sequence(detections,self.threshold)
        if value is None:self.clear();return
        self.count=self.count+1 if value==self.value and now-self.last<=.8 else 1
        self.value=value;self.last=now
    def ready(self,now):return self.count>=3 and now-self.last<=.8
