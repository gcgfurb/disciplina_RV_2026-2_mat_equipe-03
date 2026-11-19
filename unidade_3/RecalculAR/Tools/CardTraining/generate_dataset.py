"""Deterministic, session-like split-separated synthetic card scenes; no network assets."""
import argparse, concurrent.futures, hashlib, itertools, json, math
from pathlib import Path
import cv2
import numpy as np
from PIL import Image, ImageDraw
from contract import LABELS

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()

def background(rng, family):
    base=rng.integers(35,215,3).astype(np.float32)
    yy,xx=np.mgrid[:640,:640]
    pattern=family%4
    if pattern==0: texture=np.sin(xx*.08+np.sin(yy*.008))*7
    elif pattern==1:texture=((xx//48+yy//48)%2)*15-7
    elif pattern==2:texture=np.sin(xx*.7)*np.cos(yy*.6)*5
    else:texture=(xx+yy)/1280*20-10
    noise=rng.normal(0,2,(640,640,1))
    return np.clip(base+texture[:,:,None]+noise,0,255).astype(np.uint8)

def scene(split,index,valid,artworks,seed):
    rng=np.random.default_rng(seed);family=int(rng.integers(0,40))
    image=background(rng,family); labels=[]; boxes=[]
    kind='valid' if valid else ['empty','unknown','four','overlap','cropped','boundary','not_a_row'][index%7]
    n=(index%3)+1
    if kind in ['empty','unknown']:n=0
    if kind=='four':n=4
    if kind in ['overlap','not_a_row']:n=2
    choices=list(itertools.permutations(range(4),n)) if n else [()]
    classes=choices[(index//3)%len(choices)]
    centers=np.linspace(180,460,n) if n>1 else np.array([320.])
    if n==4:centers=np.linspace(115,525,4)
    if kind=='overlap':centers=np.array([300.,325.])
    for j,cls in enumerate(classes):
        card=artworks[cls];h,w=card.shape[:2]
        angle=float(rng.uniform(-math.pi,math.pi));c,s=math.cos(angle),math.sin(angle)
        corners=np.array([[-w/2,-h/2],[w/2,-h/2],[w/2,h/2],[-w/2,h/2]],np.float32)
        corners=corners@np.array([[c,s],[-s,c]],np.float32)
        corners+=rng.uniform(-.035,.035,(4,2))*min(w,h)
        span=np.ptp(corners,axis=0)
        maxw=90 if n==4 else (110 if n==3 else 155)
        factor=min(float(rng.uniform(105,155))/span[1],maxw/span[0])
        if kind=='cropped' and j==0:factor=max(factor,110/span[0])
        corners*=factor
        cx=float(centers[j]+rng.uniform(-6,6));cy=320+float(rng.uniform(-3,3))
        if kind=='overlap' and j==1:
            current_width=float(np.ptp(corners[:,0]))
            cx=previous_right+current_width*.5-min(previous_width,current_width)*.2
        if kind=='cropped' and j==0:cx=35
        if kind=='boundary' and j==0:cx=54+float(np.ptp(corners[:,0]))/2
        if kind=='not_a_row':cy=260 if j==0 else 380
        corners+=np.array([cx,cy],np.float32)
        previous_right=float(corners[:,0].max());previous_width=float(np.ptp(corners[:,0]))
        source=np.array([[0,0],[w-1,0],[w-1,h-1],[0,h-1]],np.float32)
        matrix=cv2.getPerspectiveTransform(source,corners.astype(np.float32))
        # Render only the card's local patch, not two full 640-square warps per card.
        left=max(0,int(np.floor(corners[:,0].min()))-12);right=min(640,int(np.ceil(corners[:,0].max()))+12)
        top=max(0,int(np.floor(corners[:,1].min()))-12);bottom=min(640,int(np.ceil(corners[:,1].max()))+12)
        local=np.array([[1,0,-left],[0,1,-top],[0,0,1]],np.float64)@matrix
        warped=cv2.warpPerspective(card,local,(right-left,bottom-top),flags=cv2.INTER_LINEAR)
        mask=cv2.warpPerspective(np.full((h,w),255,np.uint8),local,(right-left,bottom-top),flags=cv2.INTER_LINEAR)
        shadow=cv2.GaussianBlur(np.roll(mask,(5,5),(0,1)),(15,15),0)/255*.23
        patch=image[top:bottom,left:right]*(1-shadow[:,:,None])
        alpha=mask[:,:,None].astype(np.float32)/255
        image[top:bottom,left:right]=(patch*(1-alpha)+warped*alpha).astype(np.uint8)
        x0,y0=np.maximum(corners.min(0),0);x1,y1=np.minimum(corners.max(0),640)
        if x1>x0 and y1>y0:
            box=[float(x0/640),float(1-y1/640),float((x1-x0)/640),float((y1-y0)/640)]
            boxes.append([cls,1.,box]);labels.append(f'{cls} {(x0+x1)/1280:.7f} {(y0+y1)/1280:.7f} {(x1-x0)/640:.7f} {(y1-y0)/640:.7f}')
    if kind=='unknown':
        # Ordinary colored rectangles and arrow-like symbols, never copies of a class artwork.
        for k in range(3):
            x=120+k*160;cv2.rectangle(image,(x,270),(x+90,365),tuple(int(v) for v in rng.integers(20,235,3)),-1)
            cv2.arrowedLine(image,(x+15,320),(x+70,300),(245,245,245),8)
    exposure=float(rng.uniform(.65,1.3));image=np.clip(image*exposure+rng.uniform(-12,12),0,255).astype(np.uint8)
    if rng.random()<.4:image=cv2.GaussianBlur(image,(3,3),float(rng.uniform(.3,1.1)))
    quality=int(rng.integers(65,96))
    return image,labels,{'split':split,'seed':seed,'background_family':f'{split}-{family}',
        'valid':valid,'expected':list(classes) if valid else None,'kind':kind,'boxes':boxes,'jpeg_quality':quality}

def generate(root,artwork_dir,counts,seed=42):
    cv2.setNumThreads(1);root.mkdir(parents=True,exist_ok=False)
    artworks=[];artwork_hashes={}
    for name in LABELS:
        file=artwork_dir/f'{name}.png';rgb=cv2.cvtColor(cv2.imread(str(file)),cv2.COLOR_BGR2RGB)
        rgb=cv2.resize(rgb,(round(rgb.shape[1]*320/rgb.shape[0]),320))
        artworks.append(rgb);artwork_hashes[name]=sha(file)
    config={'generator_sha256':sha(Path(__file__)), 'seed':seed,'counts':dict(zip(['train','val','test'],counts)),'artwork_sha256':artwork_hashes,'classes':LABELS}
    (root/'generation.json').write_text(json.dumps(config,indent=2))
    manifests=[]
    for split_id,(split,count) in enumerate(zip(['train','val','test'],counts)):
        for folder in ['images','labels']:(root/split/folder).mkdir(parents=True)
        def task(i):
            valid=i<count//2 if split=='test' else i%5!=4
            image,labels,record=scene(split,i,valid,artworks,seed+split_id*10000000+i)
            name=f'{i:06d}';relative=f'{split}/images/{name}.jpg'
            cv2.imwrite(str(root/relative),cv2.cvtColor(image,cv2.COLOR_RGB2BGR),[cv2.IMWRITE_JPEG_QUALITY,record['jpeg_quality']])
            (root/split/'labels'/f'{name}.txt').write_text('\n'.join(labels))
            record['image']=relative;record['image_sha256']=sha(root/relative)
            return record
        with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
            records=list(pool.map(task,range(count)))
        with (root/f'{split}.jsonl').open('w') as f:
            for record in records:f.write(json.dumps(record)+'\n')
        manifests.extend(records)
        # Contact sheets are review artifacts, not additional training images.
        sheet=Image.new('RGB',(800,800),'white');draw=ImageDraw.Draw(sheet)
        for j,i in enumerate(np.linspace(0,count-1,16,dtype=int)):
            im=Image.open(root/records[i]['image']).resize((200,180));sheet.paste(im,((j%4)*200,(j//4)*200))
            draw.text(((j%4)*200+3,(j//4)*200+181),records[i]['kind'],fill='black')
        sheet.save(root/f'{split}-contact-sheet.jpg')
        print(f'{split}: {count} images',flush=True)
    (root/'dataset.yaml').write_text('path: '+root.resolve().as_posix()+'\ntrain: train/images\nval: val/images\ntest: test/images\nnames: [north, west, east, south]\n')
    print('Dataset ready:',root,flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--artwork',type=Path,default=Path(__file__).parent/'artwork');p.add_argument('--output',type=Path,required=True)
    p.add_argument('--counts',type=int,nargs=3,default=[6000,1000,2000]);p.add_argument('--seed',type=int,default=42)
    a=p.parse_args();generate(a.output,a.artwork,a.counts,a.seed)
