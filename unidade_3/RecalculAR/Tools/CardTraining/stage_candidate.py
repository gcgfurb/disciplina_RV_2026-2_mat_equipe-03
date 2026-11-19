"""Stage for Editor parity, or deploy only after every synthetic/export/Sentis gate passed."""
import argparse,hashlib,json,shutil
from pathlib import Path

def main():
    p=argparse.ArgumentParser();p.add_argument('--work',type=Path,required=True);p.add_argument('--deploy',action='store_true');a=p.parse_args()
    project=Path(__file__).resolve().parents[2];reports=a.work/'reports'
    report=json.loads((reports/'test.json').read_text());parity=json.loads((reports/'parity/parity.json').read_text())
    exports=list((a.work/'runs').glob('*/weights/export.json'))
    if len(exports)!=1:raise RuntimeError('Ambiguous model export')
    export=json.loads(exports[0].read_text());model=Path(export['onnx']);digest=hashlib.sha256(model.read_bytes()).hexdigest()
    calibration=json.loads((reports/'calibration.json').read_text())
    if not report['synthetic_gate_passed'] or not parity['torch_onnx_passed'] or not calibration['validation_gate_passed']:raise RuntimeError('Acceptance gate failed')
    for value in [report,parity,calibration,export]:
        if value['onnx_sha256']!=digest:raise RuntimeError('Model checksum mismatch')
    target=project/'Assets/Editor/CardModelValidation';target.mkdir(parents=True,exist_ok=True)
    (target/'.gitignore').write_text('*\n!.gitignore\n')
    if not a.deploy:
        shutil.copy2(model,target/'candidate.onnx')
        marker=target/'SMOKE_ONLY.txt'
        if marker.exists() and marker.read_text().startswith('Technical smoke validation only.'):
            marker.unlink()
            metadata=Path(str(marker)+'.meta')
            if metadata.exists():metadata.unlink()
        (target/'candidate-status.json').write_text(json.dumps({'status':'synthetic-candidate-awaiting-sentis','onnx_sha256':digest},indent=2))
        # Metadata is inside Assets/Editor; fixtures stay outside the Unity asset database.
        (target/'fixture-directory.txt').write_text(str((reports/'parity').resolve()))
        print('Staged candidate. In Unity: RecalculAR > Validate card model parity.');return
    sentis=json.loads((reports/'parity/sentis.json').read_text())
    fixture_hash=hashlib.sha256((reports/'parity/parity.json').read_bytes()).hexdigest()
    if not sentis['passed'] or sentis['fixture_manifest_sha256']!=fixture_hash or sentis['onnx_sha256']!=digest:raise RuntimeError('Sentis validation missing, failed, or stale')
    destination=project/'Assets/Resources/RecalculAR';destination.mkdir(parents=True,exist_ok=True)
    if (destination/'cards.onnx').exists():raise RuntimeError('Refusing to overwrite an existing runtime model')
    shutil.copy2(model,destination/'cards.onnx')
    (destination/'cards-calibration.json').write_text(json.dumps({'confidence':calibration['selected_threshold'],'onnx_sha256':digest,'synthetic_only':True},indent=2))
    print('Synthetic prototype installed; real-camera and Android acceptance still pending.')
if __name__=='__main__':main()
