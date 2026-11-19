"""Keep library caches/configuration in the task, never the user's home directory."""
import os
from pathlib import Path
root=Path(os.environ.get('RECALCULAR_WORK',Path(__file__).resolve().parent/'.cache'))
os.environ.setdefault('YOLO_CONFIG_DIR',str(root/'ultralytics'))
os.environ.setdefault('MPLCONFIGDIR',str(root/'matplotlib'))
os.environ.setdefault('CUBLAS_WORKSPACE_CONFIG',':4096:8')
os.environ.setdefault('YOLO_AUTOINSTALL','false')
