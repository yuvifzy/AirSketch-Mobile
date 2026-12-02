# AirSketch scorer training

The scorer uses the eight features in `FeatureExtractor.FeatureNames` and predicts
efficiency (0–100) and failure risk (0–1). Training outputs are normalized with
training-split mean/std and exported to `Assets/_Game/ML/`.

Run these commands from the repository root:

```sh
dotnet run --project Tools/DataGen -- --levels 1,2,3,4,5 --count 20000 --seed 42 --out Tools/ml/data/training_data.csv --golden Tools/ml/golden_vectors.json
python3 -m venv Tools/ml/.venv
source Tools/ml/.venv/bin/activate
python -m pip install torch numpy onnx onnxruntime
python Tools/ml/train.py
```

By default, the trainer reads `Tools/ml/data/training_data.csv`. To use another
DataGen CSV, pass `--csv path/to/file.csv`. The train/validation/test split is
80/10/10 with seed 42. Adam minimizes efficiency MSE (after dividing efficiency
by 100) plus failure BCE; early stopping selects the best validation checkpoint.

The exported opset-15 ONNX graph uses dense (`Gemm`), `Relu`, `Sigmoid`, and
`Mul` operators. The script runs ONNX Runtime parity checks against PyTorch and
fails unless the maximum absolute difference is below `1e-4`.

Generated files:

- `Tools/ml/norm.json`, `Tools/ml/metrics.json`, `Tools/ml/golden_expected.json`
- `Assets/_Game/ML/scorer.onnx`, `Assets/_Game/ML/norm.json`

`metrics.json` contains efficiency MAE and R², failure accuracy and AUC on the
test split. `golden_expected.json` contains the model outputs for the 10 feature
vectors in `golden_vectors.json`.
