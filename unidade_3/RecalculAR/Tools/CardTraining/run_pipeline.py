"""One command for generation, integrity, train/export, calibration and one-shot test.
Only accepted exports proceed to Torch/ONNX parity. Sentis remains an explicit separate gate.
"""
import runtime_paths  # configure library paths before importing ML packages
import argparse,hashlib,json,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parent

def run(script,*args):subprocess.run([sys.executable,str(ROOT/script),*map(str,args)],check=True)
def main():
    p=argparse.ArgumentParser();p.add_argument('--work',type=Path,required=True);p.add_argument('--seed',type=int,default=42);p.add_argument('--smoke',action='store_true');a=p.parse_args()
    a.work.mkdir(parents=True,exist_ok=True);dataset=a.work/'dataset';runs=a.work/'runs';reports=a.work/'reports';reports.mkdir(exist_ok=True)
    counts=[24,16,16] if a.smoke else [6000,1000,2000]
    if not dataset.exists():run('generate_dataset.py','--output',dataset,'--counts',*counts,'--seed',a.seed)
    else:
        spec=json.loads((dataset/'generation.json').read_text())
        if spec['seed']!=a.seed:raise RuntimeError('Existing dataset seed differs')
        if list(spec['counts'].values())!=counts:raise RuntimeError('Existing dataset counts differ; choose a new work directory')
        for label,digest in spec['artwork_sha256'].items():
            if hashlib.sha256((ROOT/'artwork'/f'{label}.png').read_bytes()).hexdigest()!=digest:raise RuntimeError('Artwork changed; generate a new dataset')
    run('validate_dataset.py',dataset)
    run('train_export.py','--data',dataset/'dataset.yaml','--output',runs,*(['--smoke'] if a.smoke else []))
    exports=list(runs.glob('*/weights/export.json'))
    if len(exports)!=1:raise RuntimeError('Expected one unambiguous export; choose a fresh work directory')
    exported=json.loads(exports[0].read_text());model=Path(exported['onnx'])
    if a.smoke:
        images=sorted((dataset/'val/images').glob('*.jpg'))[:3]
        run('parity.py','--weights',exported['weights'],'--model',model,'--images',*images,'--output',reports/'smoke-parity')
        print('Smoke completed. This is NOT a trained or accepted production model.');return
    run('evaluate.py','--model',model,'--dataset',dataset,'--split','val','--output',reports/'calibration.json')
    calibration=json.loads((reports/'calibration.json').read_text())
    if not calibration['validation_gate_passed']:raise RuntimeError('Validation gate failed; held-out test was not opened')
    run('evaluate.py','--model',model,'--dataset',dataset,'--split','test','--calibration',reports/'calibration.json','--output',reports/'test.json')
    if not json.loads((reports/'test.json').read_text())['synthetic_gate_passed']:raise RuntimeError('Held-out gate failed. No deployment; use fresh held-out data for another acceptance attempt')
    images=sorted((dataset/'val/images').glob('*.jpg'))[:8]
    run('parity.py','--weights',exported['weights'],'--model',model,'--images',*images,'--output',reports/'parity')
    print('Synthetic and Torch/ONNX gates passed. Next: Sentis fixtures; real-camera/device acceptance remains pending.')
if __name__=='__main__':main()
