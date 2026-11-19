"""Compare Torch and ONNX, then emit binary fixtures for the Sentis Editor gate."""
import runtime_paths  # configure library paths before importing ML packages
import argparse,hashlib,json
from pathlib import Path
import cv2,numpy as np,onnxruntime as ort,torch
from ultralytics import YOLO
from contract import preprocess,decode,sequence

def main():
    p=argparse.ArgumentParser();p.add_argument('--weights',type=Path,required=True);p.add_argument('--model',type=Path,required=True)
    p.add_argument('--images',type=Path,nargs='+',required=True);p.add_argument('--output',type=Path,required=True)
    a=p.parse_args();a.output.mkdir(parents=True,exist_ok=False)
    model=YOLO(str(a.weights)).model.eval().cpu();session=ort.InferenceSession(str(a.model),providers=['CPUExecutionProvider'])
    records=[];passed=True
    examples=[(path,None) for path in a.images]+[(a.images[0],(853,479)),(a.images[0],(479,853))]
    for i,(path,size) in enumerate(examples):
        rgb=cv2.cvtColor(cv2.imread(str(path)),cv2.COLOR_BGR2RGB)
        if size:rgb=cv2.resize(rgb,size)
        x,transform=preprocess(rgb)
        with torch.no_grad():prediction=model(torch.from_numpy(x));prediction=prediction[0] if isinstance(prediction,tuple) else prediction
        pt=prediction.numpy();output=session.run(None,{session.get_inputs()[0].name:x})[0]
        close=bool(np.allclose(pt,output,rtol=.001,atol=.001));same=sequence(decode(pt,transform))==sequence(decode(output,transform))
        passed &= close and same;x.astype('<f4').tofile(a.output/f'{i}.input.f32');output.astype('<f4').tofile(a.output/f'{i}.output.f32')
        # Original images also exercise preprocessing once imported into Unity's fixture validator.
        cv2.imwrite(str(a.output/f'{i}.png'),cv2.cvtColor(rgb,cv2.COLOR_RGB2BGR))
        records.append({'index':i,'source':str(path.resolve()),'input_sha256':hashlib.sha256((a.output/f'{i}.input.f32').read_bytes()).hexdigest(),
            'output_sha256':hashlib.sha256((a.output/f'{i}.output.f32').read_bytes()).hexdigest(),
            'image_sha256':hashlib.sha256((a.output/f'{i}.png').read_bytes()).hexdigest(),
            'max_abs':float(np.max(np.abs(pt-output))),'raw_close':close,'same_sequence':same})
    report={'torch_onnx_passed':passed,'sentis_passed':False,'onnx_sha256':hashlib.sha256(a.model.read_bytes()).hexdigest(),'fixtures':records}
    (a.output/'parity.json').write_text(json.dumps(report,indent=2));print(json.dumps(report,indent=2))
    if not passed:raise SystemExit(1)
if __name__=='__main__':main()
