"Package measured results and model candidates without claiming real-world readiness."
import argparse,csv,json,shutil
from pathlib import Path

def read(path):return json.loads(path.read_text()) if path.exists() else None

def main():
    p=argparse.ArgumentParser();p.add_argument('--work',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
    exports=list((a.work/'runs').glob('*/weights/export.json'))
    if len(exports)!=1:raise RuntimeError('A completed unambiguous export is required')
    a.output.mkdir(parents=True,exist_ok=False);reports=a.work/'reports'
    export=read(exports[0]);cal=read(reports/'calibration.json');test=read(reports/'test.json')
    parity=read(reports/'parity/parity.json');sentis=read(reports/'parity/sentis.json')
    generation=read(a.work/'dataset/generation.json');integrity=read(a.work/'dataset/integrity.json')
    summary={'synthetic_only':True,'real_camera_validated':False,'android_performance_validated':False,
        'validation_passed':bool(cal and cal['validation_gate_passed']),
        'synthetic_test_passed':bool(test and test['synthetic_gate_passed']),
        'torch_onnx_passed':bool(parity and parity['torch_onnx_passed']),
        'sentis_passed':bool(sentis and sentis['passed']),
        'export':export,'calibration':cal,'test':test,'parity':parity,'sentis':sentis,'dataset':generation,'integrity':integrity}
    results_file=exports[0].parent.parent/'results.csv'
    if results_file.exists():
        with results_file.open() as f:history=list(csv.DictReader(f))
        summary['observed_completed_epochs']=len(history)
        if history:
            best=max(history,key=lambda row:.1*float(row['metrics/mAP50(B)'])+.9*float(row['metrics/mAP50-95(B)']))
            summary['best_epoch_from_validation_fitness']=int(best['epoch'])
        shutil.copy2(results_file,a.output/'training-history.csv')
    (a.output/'training-results.json').write_text(json.dumps(summary,indent=2))
    for src,dst in [(Path(export['onnx']),'cards-candidate.onnx'),(Path(export['weights']),'best.pt'),(exports[0].parent/'requirements.lock.txt','requirements.lock.txt')]:
        if src.exists():shutil.copy2(src,a.output/dst)
    for split in ['train','val','test']:
        src=a.work/'dataset'/f'{split}-contact-sheet.jpg'
        if src.exists():shutil.copy2(src,a.output/src.name)
    rows='\n'.join(f'| {name} | {"Passed" if summary[key] else "Failed or not run"} |' for name,key in [
        ('Validation sequence gate','validation_passed'),('Held-out synthetic gate','synthetic_test_passed'),('Torch / ONNX parity','torch_onnx_passed'),('Unity Sentis parity','sentis_passed')])
    scores=test['scores'] if test else (cal['scores'] if cal else {})
    metrics='\n'.join(f'- Confidence {threshold}: exact sequence accuracy {s["exact_sequence_accuracy"]:.2%}; false acceptance {s["false_acceptance_rate"]:.2%} ({s["false_accept"]}/{s["invalid"]} invalid scenes).' for threshold,s in scores.items())
    body=f"""# RecalculAR training results

This is a **synthetic prototype** trained from the four supplied card artworks. It has not been accepted on real-camera data or measured on Android.

| Check | Result |
|---|---|
{rows}

## Measured sequence results

{metrics or 'Sequence evaluation did not complete; see training-results.json.'}

Dataset: {generation['counts']}. Class IDs: north, west, east, south. Card identity is unchanged by physical rotation. Test scenes are split-separated synthetic scenes using the same fixed deployment artworks; these results cannot establish real-world generalization.

## Files

- `cards-candidate.onnx`: exported model candidate. Do not install it without all export/Sentis gates passing.
- `best.pt`: selected training checkpoint.
- `requirements.lock.txt`: actual resolved Python environment.
- `training-results.json`: detailed metrics, confusion/failure examples, provenance and gate status.
- Contact sheets: examples from each dataset split.

## Next

Follow Tools/CardTraining/README.md in the Unity repository. Run the Editor Sentis parity gate for this exact model if pending; deploy only through stage_candidate.py --deploy. Then collect independent real capture sessions, fine-tune if needed, and measure real sequence accuracy, false acceptance, tracking/orientation and Android frame rate. Target >=95% exact sequence accuracy, <=1% false acceptance, >=30 render FPS and >=3 completed recognition updates/sec on the test device.
"""
    (a.output/'RecalculAR-training-report.md').write_text(body,encoding='utf-8');print(json.dumps({k:v for k,v in summary.items() if isinstance(v,bool)},indent=2))
if __name__=='__main__':main()
