# RecalculAR card-command implementation

## Start in Unity

The command controller attaches to the active BoardMovementRules automatically at scene load, including restart. The existing scene/prefab references remain authoritative. No manual scene editing is needed. Vuforia 11.4.4 and Sentis 2.6.1 are retained.

1. Enter Play with the board and selected doll tracked. Start the doll in a corner.
2. Click **Teste Editor** (Editor only), then 1â€“3 direction buttons. This explicit mode substitutes card input only; physical tracking remains real.
3. Wait for three consistent samples and press **Executar**. Invalid paths are rejected without moving the accepted position.
4. Move directly to the destination and let the doll settle. Press **Verificar**.
5. Retry incorrect placements, use **PrÃ³ximo turno** after success, or **Cancelar** and return to the previous accepted cell.

North is board-local +Z, not the phone compass. Accepted positions only change at initial corner placement and successful Check. The central coin completes the round only on an authorized final destination. The card preview is a separate upright camera image: arrange cards inside its cyan scanning strip, ordered as displayed.

## Model installation

There is intentionally no placeholder model. On device, a missing model disables Run and reports that recognition is unavailable. Add the trained four-class model at `Assets/Resources/RecalculAR/cards.onnx` (Resource key `RecalculAR/cards`) or assign the recognizer's model field on a configured controller. Labels must be north, west, east, south, matching CardDirection integer values.

The adapter reads Vuforia RGB888 frames (using stride), corrects screen orientation, letterboxes to RGB NCHW 640, schedules at most one inference at a time, asynchronously reads output, and validates [1,8,N] output. It uses class-agnostic NMS, rejects uncertain/overlapping/extra cards, and requires three consistent observations. Run freezes the command preview until the turn finishes. Tracking loss suspends placement acceptance; scanning readiness expires after 0.8 seconds.

## Training, still pending card artwork

Use Python 3.11 and `Tools/CardTraining/requirements.txt`. Copy the example dataset YAML and set its data root. Collect labeled photos from separate capture sessions, with combinations, real lighting/angles, and empty/background negatives. Split by session (70/15/15 train/validation/test) BEFORE augmentation. Do not put synthetic variants of the same source into different splits. Keep a manifest linking each image to its session and split.

The four supplied artworks are now preserved under Tools/CardTraining/artwork. Follow Tools/CardTraining/README.md for the isolated Python 3.11/CUDA environment, synthetic generator, smoke test, full training, calibration, one-shot held-out evaluation and gated deployment. Training/export use static opset-17 ONNX; keep the checkpoint, dependency lock, manifests and measured reports. Real-camera photos are still pending. Synthetic scores do not establish real-world accuracy.

Before shipping, evaluate complete ordered sequences, not just detector mAP: target >=95% exact-sequence accuracy on held-out supported scenes and <=1% false acceptance on negatives. Include 1â€“3 cards, duplicate directions if printed, 4-card rows, overlap, glare, cropped cards, portrait/landscape, camera pauses and tracking loss. Validate camera rotation and label identity against each physical card on the target Android device. Compare Unity bilinear preprocessing against training/export evaluation within byte-rounding tolerance using the same saved frames.

## Automated checks

`dotnet run --project Tools/CommandTests/CommandTests.csproj` executes real simulator/sequence-reader source against Unity's managed math assembly. Requires .NET 10 and Unity 6000.3.14f1 at the default Windows Hub path; for another location pass `-p:UnityEditorPath=<Editor folder>`.

These checks cover all 84 programs of length 1â€“3, directions, boundaries, intermediate obstacles, NMS, ordering, uncertain/overlapping/cropped/extra cards, stability and staleness. They do not simulate physical Vuforia tracking.

## Required physical acceptance pass

On the Android test device verify direct multi-cell moves; wrong-cell retry; out-of-bounds and intermediate obstacles; cancel-return recovery; tracking lost during Run/Check; moving the unselected doll; goal contact before Check; validated final goal; and scene restart. Ensure no stale target poses authorize success. Profile >=30 render FPS and >=3 completed recognition results/sec, single inference in flight, and stable memory across repeated pauses/restarts. Model metrics, device performance and camera orientation remain unverified until real images/model/device are available.
