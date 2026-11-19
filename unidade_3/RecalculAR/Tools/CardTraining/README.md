# RecalculAR synthetic card training

This pipeline trains a **synthetic prototype**, not a real-camera-certified model. The four supplied artworks are preserved in `artwork/`; their hashes and original filenames are recorded in `artwork/manifest.json`. IDs are north=0, west=1, east=2, south=3. Rotation does not change card identity. Do not mirror the card artwork.

## Environment

Use an isolated Python 3.11 environment. The verified hardware target is a local RTX 5070 (12 GB). Install from `requirements.txt`, which pins Torch 2.7.1+cu128, torchvision 0.22.1+cu128, and Ultralytics 8.3.161. The script verifies an actual CUDA matrix operation and refuses a silent CPU fallback. `pip freeze` is saved beside each completed export.

```powershell
py -3.11 -m venv <work>/venv
& <work>/venv/Scripts/python.exe -m pip install --upgrade pip
& <work>/venv/Scripts/python.exe -m pip install -r Tools/CardTraining/requirements.txt
& <work>/venv/Scripts/python.exe Tools/CardTraining/test_pipeline.py
& <work>/venv/Scripts/python.exe Tools/CardTraining/run_pipeline.py --work <work>/smoke --smoke
& <work>/venv/Scripts/python.exe Tools/CardTraining/run_pipeline.py --work <work>/full
```

Run from the Unity project directory. Work directories must be fresh and outside Assets; datasets, checkpoints and dependencies do not belong in the Unity asset database. Downloads are official PyTorch wheels, PyPI dependencies, and the official YOLOv8n checkpoint. Smoke training is always marked as smoke-only and cannot pass deployment gates.

## Dataset

The generator produces 6,000 train, 1,000 validation, and 2,000 held-out test images, with YOLO boxes and JSONL records. Train/validation have 80% valid rows; test has 1,000 valid and 1,000 invalid scenes. Lengths 1–3 are balanced among valid samples, covering all 40 permutations without repeating the current four physical cards. Invalid scenes include empty backgrounds, ordinary unrelated symbols, four cards, overlap, cropped/boundary cards, and non-horizontal arrangements.

Procedural table/grid/cloth/wood-like textures avoid external dataset dependencies. Background asset families, generation seeds and image hashes are separated by split; all splits intentionally share the four fixed deployment artworks. Full card rotation, perspective, shadow, exposure, blur and JPEG changes are generated explicitly. Augmentation remains off in the trainer to avoid changing sequence geometry or mirroring text. Contact sheets and `integrity.json` support visual and automated review. Sharing fixed artwork means synthetic test scores do not establish real-camera generalization.

## Training and acceptance

Fine-tune YOLOv8n at 640, batch 8, seed 42, up to 100 epochs and patience 20. Selection uses validation only. Export is FP32 ONNX, opset 17, batch 1, [1,3,640,640] input and [1,8,8400] output, with external class-agnostic NMS. No test evaluation occurs in `train_export.py`.

`evaluate.py` executes the exported model and mirrors Unity's scan region, box suppression, ordering, three-frame stability and 0.8-second expiry. Each image produces three independently jittered/exposed frames. Validation chooses the best sequence accuracy subject to <=1% false acceptance; ties prefer higher confidence. A <95% sequence accuracy blocks the held-out test.

Held-out evaluation requires calibration for the same model checksum and exclusively creates `test-evaluation.lock` before opening test records. Failed tests cannot be rerun against that same set for a new acceptance claim: generate fresh held-out data with a new `--seed` (for example, `run_pipeline.py --work <new-work> --seed 43`). A manifest registry also blocks accidentally copying the same test set to a different directory. Reports contain exact sequence accuracy, false acceptance, per-class confusion, missed/false detections, CPU inference latency and failure examples. Ultralytics validation metrics are recorded separately in `export.json`.

## Parity and Unity installation

After synthetic gates pass, `parity.py` compares Torch and ONNX on identical tensors and saves binary inputs/outputs plus source images. The exported model is not automatically installed in Resources.

```powershell
& <python> Tools/CardTraining/stage_candidate.py --work <work>/full
```

This stages an Editor-only ONNX candidate. In Unity choose **RecalculAR > Validate card model parity**. That validator exercises the same `CardImagePreprocessor` as the runtime adapter, then compares Sentis CPU and available GPU results to ONNX fixtures. A checksum-linked report (`sentis.json`) records whether the gates passed. Inspect any mismatch instead of relaxing tolerances to conceal it.

```powershell
& <python> Tools/CardTraining/stage_candidate.py --work <work>/full --deploy
```

Deployment requires passing synthetic/test, Torch/ONNX, and Sentis reports for the same model/fixture checksums and refuses to overwrite an existing runtime model. It copies `cards.onnx` and calibrated confidence to `Assets/Resources/RecalculAR/`; the turn controller loads this confidence at startup. Installation still produces a synthetic prototype. The existing Vuforia licensing/Editor startup issue may block the Sentis gate; never substitute a fabricated passing report.

## Real-world follow-up

Collect independent photos/videos of the actual printed cards and board from the target Android device. Split real capture sessions BEFORE augmentation. Fine-tune using only real training/validation sessions and hold out independent real test sessions. Recheck >=95% sequence accuracy, <=1% false acceptance, orientation, glare/blur, unknown/cropped cards and temporal readiness. Then measure >=30 rendering FPS, >=3 completed recognition updates/sec and stable memory. No synthetic report can satisfy this device acceptance step.

## Package measured deliverables

After the run and applicable parity gates finish, use `publish_report.py --work <work>/full --output <new-output-folder>`. It copies the candidate, checkpoint, dependency lock, contact sheets and measured reports, with explicit failed/pending gates. It never turns a failed model into an accepted one.
