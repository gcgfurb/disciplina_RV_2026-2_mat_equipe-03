"""Train/validate only; never touch held-out test data. Python 3.11, Windows spawn-safe."""
import runtime_paths  # configure library paths before importing ML packages
import argparse, hashlib, json, os, subprocess, sys
from pathlib import Path
os.environ.setdefault('CUBLAS_WORKSPACE_CONFIG',':4096:8')

def main():
    import torch, yaml, onnx
    from ultralytics import YOLO
    from contract import LABELS
    parser=argparse.ArgumentParser();parser.add_argument('--data',type=Path,required=True)
    parser.add_argument('--output',type=Path,required=True);parser.add_argument('--device',default='0')
    parser.add_argument('--epochs',type=int,default=100);parser.add_argument('--smoke',action='store_true')
    args=parser.parse_args();config=yaml.safe_load(args.data.read_text())
    names=config['names'];names=[names[i] for i in sorted(names)] if isinstance(names,dict) else names
    if names!=LABELS:raise ValueError('Incorrect class order')
    if args.device!='cpu':
        if not torch.cuda.is_available():raise RuntimeError('CUDA is unavailable; do not silently switch to CPU')
        x=torch.randn(64,64,device='cuda');(x@x).sum().item()
        print('CUDA verified:',torch.cuda.get_device_name(0),flush=True)
    args.output.mkdir(parents=True,exist_ok=True)
    model=YOLO('yolov8n.pt')
    model.train(data=str(args.data.resolve()),imgsz=640,epochs=2 if args.smoke else args.epochs,
        patience=20,batch=8,seed=42,deterministic=True,device=args.device,project=str(args.output.resolve()),
        name='smoke' if args.smoke else 'cards',exist_ok=False,workers=2,
        degrees=0,fliplr=0,flipud=0,mosaic=0,mixup=0,copy_paste=0,translate=0,scale=0,shear=0,perspective=0,
        hsv_h=0,hsv_s=0,hsv_v=0,cache=False,plots=True)
    best_path=Path(model.trainer.best);best=YOLO(str(best_path))
    metrics=best.val(data=str(args.data.resolve()),split='val',imgsz=640,conf=.25,iou=.45,device=args.device)
    exported=Path(best.export(format='onnx',imgsz=640,batch=1,dynamic=False,opset=17,simplify=False,half=False,nms=False,device='cpu'))
    graph=onnx.load(str(exported));onnx.checker.check_model(graph)
    shape=lambda v:[d.dim_value for d in v.type.tensor_type.shape.dim]
    if shape(graph.graph.input[0])!=[1,3,640,640] or shape(graph.graph.output[0])!=[1,8,8400]:
        raise RuntimeError('Export does not match Unity contract')
    report={'status':'smoke-only' if args.smoke else 'candidate-not-yet-accepted','weights':str(best_path.resolve()),
        'onnx':str(exported.resolve()),'onnx_sha256':hashlib.sha256(exported.read_bytes()).hexdigest(),
        'validation_detection_metrics':metrics.results_dict,'epochs_requested':2 if args.smoke else args.epochs,
        'epochs_completed':int(model.trainer.epoch+1),'best_epoch':int(model.trainer.stopper.best_epoch),
        'real_camera_validated':False,'sentis_validated':False,
        'environment':{'python':sys.version,'torch':torch.__version__,'cuda_runtime':torch.version.cuda,
        'device':torch.cuda.get_device_name(0) if torch.cuda.is_available() else 'cpu'}}
    (exported.parent/'export.json').write_text(json.dumps(report,indent=2,default=float))
    lock=subprocess.check_output([sys.executable,'-m','pip','freeze'],text=True)
    (exported.parent/'requirements.lock.txt').write_text(lock)
    print(json.dumps(report,indent=2),flush=True)

if __name__=='__main__':main()
