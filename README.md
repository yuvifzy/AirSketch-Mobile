# AirSketch Mobile

A gamified offline Android drone-pathing game built with **Unity 6 LTS (URP)**, **AR Foundation (ARCore)**, and an on-device **ML path scorer (Unity Sentis)**.

## Architecture

- `Assets/_Game/Scripts/Sim/` (`AirSketch.Sim`): Pure C# 9 deterministic simulation core (no `UnityEngine` references).
- `Assets/_Game/Scripts/App/` (`AirSketch.App`): Game flow, level loading, save service, hint engine, and scorer service.
- `Assets/_Game/Scripts/View/` (`AirSketch.View`): City rendering, path lines, drone views, warnings, and AR/2D camera adapters.
- `Assets/_Game/Scripts/UI/`: Neo-brutalist UI screens and widgets.
- `Assets/_Game/Scripts/Platform/` (`AirSketch.Platform`): Android haptics and AR bootstrap.
- `Assets/Tests/EditMode/` (`AirSketch.Tests.EditMode`): NUnit unit tests for the simulation core.
- `Tools/SimTests/`: Standalone `.NET 8` test harness compiling `AirSketch.Sim` and `EditMode` tests without Unity.
- `Tools/ml/` & `Tools/DataGen/`: ML training pipeline (PyTorch → ONNX) and batch data generation.

## Running Sim Tests (without Unity)

```bash
dotnet test Tools/SimTests
```

## Documentation

- Product requirements: `Air Sketch Product Requirements Document v2.md`
- Technical blueprint: `AirSketch_Blueprint.md`
- Third-party licences: `CREDITS.md`
