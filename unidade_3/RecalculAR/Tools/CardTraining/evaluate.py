"""Validation calibration or one-shot held-out testing using exported ONNX + Unity rules."""
import argparse, hashlib, json, time
from pathlib import Path
import cv2,numpy as np,onnxruntime as ort
from contract import THRESHOLDS,Reader,decode,preprocess,iou

def frames(image,seed):
    rng=np.random.default_rng(seed+987654)
    for i in range(3):
        dx,dy=rng.uniform(-.8,.8,2)
        shifted=cv2.warpAffine(image,np.array([[1,0,dx],[0,1,dy]],np.float32),(image.shape[1],image.shape[0]),borderMode=cv2.BORDER_REFLECT)
        yield np.clip(shifted.astype(np.float32)*rng.uniform(.97,1.03)+rng.uniform(-2,2),0,255).astype(np.uint8)

def evaluate(model,dataset,split,thresholds,output):
    options=ort.SessionOptions();options.intra_op_num_threads=2;options.inter_op_num_threads=1
    session=ort.InferenceSession(str(model),sess_options=options,providers=['CPUExecutionProvider'])
    records=[json.loads(s) for s in (dataset/f'{split}.jsonl').read_text().splitlines()]
    scores={t:{'valid':0,'exact':0,'invalid':0,'false_accept':0} for t in thresholds}
    failures=[];confusion=np.zeros((4,5),int);false_positives=np.zeros(4,int);latencies=[]
    for index,record in enumerate(records):
        image=cv2.cvtColor(cv2.imread(str(dataset/record['image'])),cv2.COLOR_BGR2RGB)
        readers={t:Reader(t) for t in thresholds}
        for frame_index,frame in enumerate(frames(image,record['seed'])):
            tensor,transform=preprocess(frame);start=time.perf_counter()
            raw=session.run(None,{session.get_inputs()[0].name:tensor})[0];latencies.append(time.perf_counter()-start)
            detections=decode(raw,transform)
            for reader in readers.values():reader.submit(detections,frame_index*.2)
            if frame_index==1:
                # Greedy IoU matching is a diagnostic confusion matrix; detector mAP is reported by Ultralytics separately.
                remaining=list(record['boxes']);kept=[]
                for pred in sorted(detections,key=lambda d:-d[1]):
                    if pred[1]<.75 or any(iou(pred[2],k[2])>.45 for k in kept):continue
                    kept.append(pred)
                    matches=[(iou(pred[2],g[2]),j) for j,g in enumerate(remaining)]
                    overlap,j=max(matches,default=(0,-1))
                    if overlap>=.5:
                        gt=remaining.pop(j);confusion[gt[0],pred[0]]+=1
                    else:false_positives[pred[0]]+=1
                for gt in remaining:confusion[gt[0],4]+=1
        for threshold,reader in readers.items():
            s=scores[threshold];ready=reader.ready(.4)
            if record['valid']:
                s['valid']+=1;correct=ready and reader.value==tuple(record['expected']);s['exact']+=int(correct)
                failed=not correct
            else:s['invalid']+=1;s['false_accept']+=int(ready);failed=ready
            if failed and len(failures)<100:failures.append({'image':record['image'],'threshold':threshold,'expected':record['expected'],'predicted':reader.value if ready else None,'kind':record['kind']})
        if index%100==0:print(f'{split}: {index}/{len(records)}',flush=True)
    for s in scores.values():
        s['exact_sequence_accuracy']=s['exact']/max(1,s['valid']);s['false_acceptance_rate']=s['false_accept']/max(1,s['invalid'])
    report={'split':split,'synthetic_only':True,'onnx_sha256':hashlib.sha256(model.read_bytes()).hexdigest(),
        'manifest_sha256':hashlib.sha256((dataset/f'{split}.jsonl').read_bytes()).hexdigest(),
        'scores':scores,'confusion_rows_true_columns_pred_plus_missed':confusion.tolist(),
        'false_positive_counts':false_positives.tolist(),'diagnostic_confidence':.75,
        'onnx_cpu_median_ms':float(np.median(latencies)*1000),'examples':failures}
    if split=='val':
        eligible=[t for t,s in scores.items() if s['false_acceptance_rate']<=.01]
        selected=max(eligible,key=lambda t:(scores[t]['exact_sequence_accuracy'],t)) if eligible else None
        report['selected_threshold']=selected
        report['validation_gate_passed']=selected is not None and scores[selected]['exact_sequence_accuracy']>=.95
    else:
        s=next(iter(scores.values()));report['synthetic_gate_passed']=s['exact_sequence_accuracy']>=.95 and s['false_acceptance_rate']<=.01
    output.write_text(json.dumps(report,indent=2));print(json.dumps({k:v for k,v in report.items() if k not in ['examples','confusion_rows_true_columns_pred_plus_missed']},indent=2),flush=True)
    return report

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--model',type=Path,required=True);p.add_argument('--dataset',type=Path,required=True)
    p.add_argument('--split',choices=['val','test'],required=True);p.add_argument('--calibration',type=Path);p.add_argument('--output',type=Path,required=True)
    a=p.parse_args();a.output.parent.mkdir(parents=True,exist_ok=True)
    if a.output.exists():raise SystemExit('Refusing to overwrite an evaluation report')
    thresholds=THRESHOLDS
    if a.split=='test':
        if not a.calibration:raise SystemExit('--calibration is required for test')
        config=json.loads(a.calibration.read_text())
        digest=hashlib.sha256(a.model.read_bytes()).hexdigest()
        if config['onnx_sha256']!=digest or not config.get('validation_gate_passed'):raise SystemExit('Calibration/model mismatch or failed validation gate')
        thresholds=[float(config['selected_threshold'])]
        # A manifest registry also prevents accidental reuse after copying a test dataset to another work directory.
        registry=Path(__file__).resolve().parent/'.cache'/'heldout-registry';registry.mkdir(parents=True,exist_ok=True)
        manifest_digest=hashlib.sha256((a.dataset/'test.jsonl').read_bytes()).hexdigest()
        with (registry/f'{manifest_digest}.json').open('x') as entry:
            json.dump({'dataset':str(a.dataset.resolve()),'model_sha256':digest,'report':str(a.output.resolve())},entry)
        # Reserve the test set BEFORE reading it. A failed run remains recorded; no force override.
        with (a.dataset/'test-evaluation.lock').open('x') as lock:json.dump({'model_sha256':digest,'calibration':str(a.calibration.resolve()),'report':str(a.output.resolve())},lock)
    evaluate(a.model,a.dataset,a.split,thresholds,a.output)
