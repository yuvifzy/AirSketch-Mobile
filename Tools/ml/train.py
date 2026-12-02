#!/usr/bin/env python3
"""Train, validate, and export the AirSketch path scorer."""

from __future__ import annotations

import argparse
import csv
import json
import math
import random
import shutil
import tempfile
from pathlib import Path
from typing import Any

import numpy as np
import onnx
import onnxruntime as ort
import torch
from torch import nn
from torch.nn import functional as F


REPO_ROOT = Path(__file__).resolve().parents[2]
ML_DIR = REPO_ROOT / "Tools" / "ml"
DEFAULT_CSV = ML_DIR / "data" / "training_data.csv"
GOLDEN_VECTORS_PATH = ML_DIR / "golden_vectors.json"
ASSET_DIR = REPO_ROOT / "Assets" / "_Game" / "ML"

SEED = 42
BATCH_SIZE = 256
MAX_EPOCHS = 300
PATIENCE = 20
LEARNING_RATE = 1e-3
ONNX_OPSET = 15
ONNX_TOLERANCE = 1e-4

FEATURE_COLUMNS = (
    "n_L",
    "n_N",
    "n_T",
    "n_E",
    "closest_hazard_dist",
    "predicted_near_misses",
    "congestion_index",
    "wind_alignment",
)
CSV_COLUMNS = ("level_id", *FEATURE_COLUMNS, "efficiency", "failed")


class Scorer(nn.Module):
    """8 -> 32 -> 16 -> 2 scorer; outputs efficiency percent and failure risk."""

    def __init__(self) -> None:
        super().__init__()
        self.layers = nn.Sequential(
            nn.Linear(len(FEATURE_COLUMNS), 32),
            nn.ReLU(),
            nn.Linear(32, 16),
            nn.ReLU(),
            nn.Linear(16, 2),
        )
        self.register_buffer("output_scale", torch.tensor([100.0, 1.0]))

    def forward(self, features: torch.Tensor) -> torch.Tensor:
        return torch.sigmoid(self.layers(features)) * self.output_scale


def read_dataset(csv_path: Path) -> tuple[np.ndarray, np.ndarray]:
    if not csv_path.is_file():
        raise FileNotFoundError(
            f"Training CSV not found: {csv_path}\n"
            "Generate it first with the DataGen command in Tools/ml/README.md."
        )

    feature_rows: list[list[float]] = []
    label_rows: list[list[float]] = []
    with csv_path.open("r", newline="", encoding="utf-8-sig") as source:
        reader = csv.DictReader(source)
        if reader.fieldnames is None:
            raise ValueError(f"Training CSV has no header: {csv_path}")
        missing = [column for column in CSV_COLUMNS if column not in reader.fieldnames]
        if missing:
            raise ValueError(f"Training CSV is missing columns: {', '.join(missing)}")

        for line_number, row in enumerate(reader, start=2):
            try:
                features = [float(row[name]) for name in FEATURE_COLUMNS]
                efficiency = float(row["efficiency"])
                failed = float(row["failed"])
            except (TypeError, ValueError) as error:
                raise ValueError(
                    f"Invalid numeric value in {csv_path}:{line_number}"
                ) from error

            values = features + [efficiency, failed]
            if not all(math.isfinite(value) for value in values):
                raise ValueError(f"Non-finite value in {csv_path}:{line_number}")
            if not 0.0 <= efficiency <= 100.0:
                raise ValueError(
                    f"Efficiency must be in [0, 100] at {csv_path}:{line_number}"
                )
            if failed not in (0.0, 1.0):
                raise ValueError(
                    f"Failure label must be 0 or 1 at {csv_path}:{line_number}"
                )
            feature_rows.append(features)
            label_rows.append([efficiency, failed])

    if len(feature_rows) < 10:
        raise ValueError("Training requires at least 10 CSV rows for an 80/10/10 split.")

    return (
        np.asarray(feature_rows, dtype=np.float64),
        np.asarray(label_rows, dtype=np.float32),
    )


def split_indices(row_count: int) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    generator = torch.Generator(device="cpu").manual_seed(SEED)
    indices = torch.randperm(row_count, generator=generator).numpy()
    train_end = int(row_count * 0.8)
    validation_end = train_end + int(row_count * 0.1)
    train = indices[:train_end]
    validation = indices[train_end:validation_end]
    test = indices[validation_end:]
    if min(len(train), len(validation), len(test)) == 0:
        raise ValueError("The dataset is too small to create non-empty 80/10/10 splits.")
    return train, validation, test


def calculate_normalization(
    features: np.ndarray, training_indices: np.ndarray
) -> tuple[np.ndarray, np.ndarray]:
    training_features = features[training_indices]
    mean = training_features.mean(axis=0)
    std = training_features.std(axis=0)
    std[std < 1e-12] = 1.0
    return mean, std


def make_tensors(
    features: np.ndarray, labels: np.ndarray, mean: np.ndarray, std: np.ndarray
) -> tuple[torch.Tensor, torch.Tensor]:
    normalized = ((features - mean) / std).astype(np.float32)
    return torch.from_numpy(normalized), torch.from_numpy(labels)


def combined_loss(predictions: torch.Tensor, labels: torch.Tensor) -> torch.Tensor:
    efficiency_loss = F.mse_loss(
        predictions[:, 0] / 100.0,
        labels[:, 0] / 100.0,
    )
    failure_loss = F.binary_cross_entropy(predictions[:, 1], labels[:, 1])
    return efficiency_loss + failure_loss


def train_model(
    inputs: torch.Tensor,
    labels: torch.Tensor,
    train_indices: np.ndarray,
    validation_indices: np.ndarray,
) -> tuple[Scorer, int, int, float]:
    model = Scorer()
    optimizer = torch.optim.Adam(model.parameters(), lr=LEARNING_RATE)
    train_inputs = inputs[train_indices]
    train_labels = labels[train_indices]
    validation_inputs = inputs[validation_indices]
    validation_labels = labels[validation_indices]
    shuffle_generator = torch.Generator(device="cpu").manual_seed(SEED)
    best_loss = float("inf")
    best_state: dict[str, torch.Tensor] | None = None
    best_epoch = 0
    epochs_trained = 0
    epochs_without_improvement = 0

    for epoch in range(1, MAX_EPOCHS + 1):
        epochs_trained = epoch
        model.train()
        order = torch.randperm(len(train_inputs), generator=shuffle_generator)
        for start in range(0, len(order), BATCH_SIZE):
            batch_indices = order[start : start + BATCH_SIZE]
            predictions = model(train_inputs[batch_indices])
            loss = combined_loss(predictions, train_labels[batch_indices])
            optimizer.zero_grad()
            loss.backward()
            optimizer.step()

        model.eval()
        with torch.no_grad():
            validation_loss = combined_loss(
                model(validation_inputs), validation_labels
            ).item()

        if validation_loss < best_loss - 1e-8:
            best_loss = validation_loss
            best_epoch = epoch
            best_state = {
                name: value.detach().clone()
                for name, value in model.state_dict().items()
            }
            epochs_without_improvement = 0
        else:
            epochs_without_improvement += 1

        if epochs_without_improvement >= PATIENCE:
            break

    if best_state is None:
        raise RuntimeError("Training did not produce a validation checkpoint.")
    model.load_state_dict(best_state)
    model.eval()
    return model, best_epoch, epochs_trained, best_loss


def binary_auc(labels: np.ndarray, probabilities: np.ndarray) -> float:
    positive = labels == 1
    positive_count = int(positive.sum())
    negative_count = len(labels) - positive_count
    if positive_count == 0 or negative_count == 0:
        raise ValueError("The test split must contain both failure classes to compute AUC.")

    order = np.argsort(probabilities, kind="mergesort")
    ranks = np.empty(len(order), dtype=np.float64)
    index = 0
    while index < len(order):
        end = index + 1
        while (
            end < len(order)
            and probabilities[order[end]] == probabilities[order[index]]
        ):
            end += 1
        average_rank = ((index + 1) + end) / 2.0
        ranks[order[index:end]] = average_rank
        index = end

    positive_rank_sum = ranks[positive].sum()
    return float(
        (positive_rank_sum - positive_count * (positive_count + 1) / 2.0)
        / (positive_count * negative_count)
    )


def evaluate(
    predictions: np.ndarray, labels: np.ndarray
) -> dict[str, float]:
    efficiency = labels[:, 0]
    predicted_efficiency = predictions[:, 0]
    residual_sum = float(np.square(efficiency - predicted_efficiency).sum())
    total_sum = float(np.square(efficiency - efficiency.mean()).sum())
    if total_sum == 0.0:
        raise ValueError("Efficiency labels in the test split have no variance; R² is undefined.")

    failure_labels = labels[:, 1].astype(np.int64)
    failure_probabilities = predictions[:, 1]
    failure_predictions = (failure_probabilities >= 0.5).astype(np.int64)
    return {
        "efficiency_mae": float(np.abs(efficiency - predicted_efficiency).mean()),
        "efficiency_r2": 1.0 - residual_sum / total_sum,
        "failure_accuracy": float((failure_predictions == failure_labels).mean()),
        "failure_auc": binary_auc(failure_labels, failure_probabilities),
    }


def export_and_verify(
    model: Scorer, test_inputs: torch.Tensor
) -> tuple[Path, float]:
    with tempfile.TemporaryDirectory(prefix="scorer-", dir=ML_DIR) as temporary_dir:
        temporary_model = Path(temporary_dir) / "scorer.onnx"
        example = test_inputs[: min(2, len(test_inputs))]
        torch.onnx.export(
            model,
            example,
            str(temporary_model),
            input_names=["features"],
            output_names=["outputs"],
            dynamic_axes={"features": {0: "batch"}, "outputs": {0: "batch"}},
            opset_version=ONNX_OPSET,
            do_constant_folding=True,
            dynamo=False,
        )

        onnx_model = onnx.load(str(temporary_model))
        onnx.checker.check_model(onnx_model)
        allowed_operators = {"Gemm", "Relu", "Sigmoid", "Mul"}
        operators = {node.op_type for node in onnx_model.graph.node}
        unsupported = sorted(operators - allowed_operators)
        if unsupported:
            raise RuntimeError(
                "ONNX graph contains unsupported operators: " + ", ".join(unsupported)
            )

        session = ort.InferenceSession(
            str(temporary_model), providers=["CPUExecutionProvider"]
        )
        with torch.no_grad():
            torch_outputs = model(test_inputs).cpu().numpy()
        onnx_outputs = session.run(
            ["outputs"], {"features": test_inputs.cpu().numpy()}
        )[0]
        max_abs_diff = float(np.max(np.abs(torch_outputs - onnx_outputs)))
        if not math.isfinite(max_abs_diff) or max_abs_diff >= ONNX_TOLERANCE:
            raise RuntimeError(
                f"ONNX parity failed: max absolute difference {max_abs_diff:.8g} "
                f"is not less than {ONNX_TOLERANCE:g}."
            )

        verified_model = ML_DIR / "scorer.verified.onnx"
        shutil.copyfile(temporary_model, verified_model)

    return verified_model, max_abs_diff


def write_json(path: Path, payload: Any) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(payload, indent=2, allow_nan=False) + "\n", encoding="utf-8")


def create_golden_expected(
    model: Scorer, mean: np.ndarray, std: np.ndarray
) -> dict[str, Any]:
    with GOLDEN_VECTORS_PATH.open("r", encoding="utf-8") as source:
        golden_vectors = json.load(source)
    if len(golden_vectors) != 10:
        raise ValueError(
            f"Expected exactly 10 golden vectors, found {len(golden_vectors)}."
        )

    raw_features = np.asarray(
        [vector["features"] for vector in golden_vectors], dtype=np.float64
    )
    normalized_features = torch.from_numpy(
        ((raw_features - mean) / std).astype(np.float32)
    )
    with torch.no_grad():
        predictions = model(normalized_features).cpu().numpy()

    vectors = []
    for vector, prediction in zip(golden_vectors, predictions):
        vectors.append(
            {
                "levelId": vector["levelId"],
                "category": vector["category"],
                "features": [float(value) for value in vector["features"]],
                "expected": {
                    "efficiency": float(prediction[0]),
                    "failRisk": float(prediction[1]),
                },
            }
        )
    return {
        "seed": SEED,
        "featureNames": list(FEATURE_COLUMNS),
        "vectors": vectors,
    }


def run(csv_path: Path) -> dict[str, Any]:
    random.seed(SEED)
    np.random.seed(SEED)
    torch.manual_seed(SEED)
    torch.use_deterministic_algorithms(True)

    features, labels = read_dataset(csv_path)
    train_indices, validation_indices, test_indices = split_indices(len(features))
    mean, std = calculate_normalization(features, train_indices)
    inputs, tensor_labels = make_tensors(features, labels, mean, std)

    model, best_epoch, epochs_trained, best_validation_loss = train_model(
        inputs, tensor_labels, train_indices, validation_indices
    )
    verified_model, max_abs_diff = export_and_verify(model, inputs[test_indices])

    with torch.no_grad():
        test_predictions = model(inputs[test_indices]).cpu().numpy()
    test_metrics = evaluate(test_predictions, labels[test_indices])

    normalization = {
        "featureNames": list(FEATURE_COLUMNS),
        "mean": [float(value) for value in mean],
        "std": [float(value) for value in std],
    }
    metrics: dict[str, Any] = {
        "seed": SEED,
        "split": {
            "train": len(train_indices),
            "validation": len(validation_indices),
            "test": len(test_indices),
        },
        "epochsTrained": epochs_trained,
        "bestEpoch": best_epoch,
        "bestValidationLoss": best_validation_loss,
        "onnxOpset": ONNX_OPSET,
        "onnxMaxAbsDiff": max_abs_diff,
        "test": test_metrics,
    }
    golden_expected = create_golden_expected(model, mean, std)

    write_json(ML_DIR / "norm.json", normalization)
    shutil.copyfile(ML_DIR / "norm.json", ASSET_DIR / "norm.json")
    shutil.copyfile(verified_model, ASSET_DIR / "scorer.onnx")
    verified_model.unlink()
    write_json(ML_DIR / "metrics.json", metrics)
    write_json(ML_DIR / "golden_expected.json", golden_expected)
    return metrics


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--csv",
        type=Path,
        default=DEFAULT_CSV,
        help=f"DataGen CSV path (default: {DEFAULT_CSV.relative_to(REPO_ROOT)})",
    )
    args = parser.parse_args()
    csv_path = args.csv if args.csv.is_absolute() else REPO_ROOT / args.csv
    metrics = run(csv_path.resolve())
    print(json.dumps(metrics, indent=2, allow_nan=False))


if __name__ == "__main__":
    main()
