import argparse,json,hashlib
from collections import Counter
from pathlib import Path
from PIL import Image
from contract import sequence

def validate(root):
    seen_hashes=set();families=set();seeds=set();summary={}
    spec=json.loads((root/'generation.json').read_text())
    for split in ['train','val','test']:
        records=[json.loads(line) for line in (root/f'{split}.jsonl').read_text().splitlines()]
        assert len(records)==spec['counts'][split], 'Manifest count mismatch'
        local_families=set();counts=Counter();kinds=Counter();valid_count=0
        for r in records:
            path=root/r['image'];actual=hashlib.sha256(path.read_bytes()).hexdigest()
            assert actual==r['image_sha256'] and actual not in seen_hashes,'Duplicate or changed image'
            seen_hashes.add(actual);assert r['seed'] not in seeds;seeds.add(r['seed'])
            local_families.add(r['background_family']);kinds[r['kind']]+=1
            with Image.open(path) as image:assert image.size==(640,640)
            lines=(root/split/'labels'/f'{path.stem}.txt').read_text().splitlines()
            assert len(lines)==len(r['boxes'])
            for line in lines:
                c,x,y,w,h=map(float,line.split());assert c in range(4) and 0<=x<=1 and 0<=y<=1 and 0<w<=1 and 0<h<=1
                assert x-w/2>=-1e-6 and x+w/2<=1+1e-6 and y-h/2>=-1e-6 and y+h/2<=1+1e-6
                counts[int(c)]+=1
            predicted=sequence(r['boxes'])
            if r['valid']:
                valid_count+=1;assert predicted==tuple(r['expected']),f'Valid geometry rejected: {path}'
            else:assert predicted is None,f'Invalid geometry accepted: {path}'
        assert not families.intersection(local_families),'Background split leakage';families.update(local_families)
        summary[split]={'images':len(records),'valid':valid_count,'classes':dict(counts),'kinds':dict(kinds)}
    (root/'integrity.json').write_text(json.dumps(summary,indent=2));return summary
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('dataset',type=Path);a=p.parse_args();print(json.dumps(validate(a.dataset),indent=2))
