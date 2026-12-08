# AirSketch — Project Blueprint (Agent Context File)

> **Audience:** AI coding agents (Copilot, Antigravity, Claude, etc.) and the human developer.
> Read this whole file before writing code. When a request conflicts with this file, follow this file and flag the conflict.
> Everything here is scoped for **one main developer, offline-only, Android, Unity (C#)**.
> **Source of truth:** `Air Sketch Product Requirements Document v2.md`. This blueprint implements it; if the two ever differ, the v2 PRD wins.

---

## 0. One-paragraph summary

AirSketch is a gamified Android game where the player draws flight paths for 1–3 drones across a small procedurally generated city inspired by real cities (Level 1 Bangalore … Level 10 New York; five-level MVP cut in section 6). The player chooses **AR mode** (city on a real table via ARCore) or **non-AR mode** (same city on screen) before each level. The app gives live feedback (efficiency meter, coloured path, warning icons, haptics), then simulates the flight and scores it with a weighted cost function. An on-device neural network (**path scorer**) predicts efficiency and failure risk in real time, and an **A\*** planner produces a reference route shown beside the player's. Underneath the game it is a simplified model of drone traffic management (path planning, energy, wind, separation, congestion).

---

## 1. Glossary (use these exact terms in code and docs)

| Term | Meaning |
|---|---|
| **Sim core** | Pure C# simulation + scoring, no Unity scene dependencies. Single source of truth. |
| **Reference path** | A\*-generated path used to normalise scores (`*_ref` values). |
| **Path scorer** | Small neural net (ONNX → Unity Sentis) predicting efficiency + failure risk while drawing. |
| **Hazard** | Building, no-fly zone, or another drone. |
| **Near-miss** | Passing within the safety margin of a hazard without colliding. |
| **Congestion** | Too many drones in one area, or several drones sharing one path segment. |
| **Cell** | One unit of the map grid; all distances are in cells. |
| **Level seed** | Fixed integer per level so levels are random-looking but reproducible. |

---

## 2. Scope and cut order

### Must have (MVP — never cut)
- Non-AR mode (top-down view of the city) and **AR mode** (city on a detected table plane)
- Finger drawing of paths, one path per drone
- Simulation with: no-fly zones, buildings, drone–drone collision, battery
- Weighted-cost scoring with efficiency meter, stars, results screen
- **ML path scorer** running offline on the phone
- **A\* reference route** and side-by-side comparison screen
- **Haptics** (never omitted)
- Local JSON save (progress, scores, settings)
- Gamified UI (neo-brutalist style, section 10)
- Levels 1–5 (the five-level MVP set, section 6)

### Should have
- Levels 6–10 (full set)
- Wind + weather presets, congestion scoring
- Rule-based improvement hints on results screen
- Learn cards (short educational blurbs unlocked per level)
- Per-drone launch delay slider

### Stretch (cut first)
- RL agent (Unity ML-Agents PPO) that flies its own route for comparison
- Endless/practice mode with random seeds
- Replay of best run

### Cut order if time runs out
1. RL agent
2. Levels 6–10 (ship the five-level MVP)
3. Weather variety (keep clear + one windy preset)
4. Hints and learn-card polish

**Never cut:** AR mode, ML scorer, haptics, A\* comparison, offline operation.

---

## 3. Tech stack

| Concern | Choice | Notes for agents |
|---|---|---|
| Engine | **Unity 6 LTS** (verify current LTS in Unity Hub), C# | Use IL2CPP + ARM64 for release builds |
| Render pipeline | URP | AR with URP needs the **AR Background Renderer Feature** added to the URP renderer |
| AR | **AR Foundation + ARCore XR Plugin** | `ARPlaneManager` (horizontal only), `ARRaycastManager`, `ARSession`. Check `ARSession.CheckAvailability()` and fall back to non-AR |
| City rendering | One low-poly city prefab (extruded building footprints, flat colours) | **Same prefab for both modes.** Non-AR = top-down orthographic camera; AR = prefab placed on the table |
| UI | uGUI + TextMeshPro, **DOTween (free)** for animation | No paid assets |
| ML training | Python, PyTorch, export to **ONNX** | Only Linear, ReLU, Sigmoid ops so Sentis supports it (export with opset 15 and verify) |
| ML inference | **Unity Sentis** (renamed *Inference Engine* in newer Unity 6 versions; check Package Manager for the current package name) | CPU backend is enough for a model this small |
| Baseline planner | A\* in C# | Matches the scoring formula (turn-aware) |
| Storage | JSON in `Application.persistentDataPath` | Newtonsoft JSON package or `JsonUtility` |
| Haptics | Custom Android wrapper via `AndroidJavaObject` | Section 9 |
| Assets | Kenney (CC0) icons/sfx, Google Fonts (OFL), AI-generated sprites/icons | Keep licences in `CREDITS.md` |
| Version control | Git + GitHub | Small commits; never commit `Library/`, `Temp/`, `Builds/` |

**Fonts/palette (inspired by the old web mockup, not copied):** warm cream background, thick black outlines, hard offset shadows, tilted sticker labels, bright blue + green accents. Suggested starting tokens (tune freely):

| Token | Hex |
|---|---|
| `cream` | `#FFF6E5` |
| `ink` | `#111111` |
| `blue` | `#3B6CFF` |
| `green` | `#2ED47A` |
| `amber` | `#FFB020` |
| `red` | `#FF4D4D` |

Headings: a chunky display face (e.g. Lilita One, Archivo Black, or Bowlby One). Body: a rounded sans (e.g. Nunito or DM Sans). All are free Google Fonts.

---

## 4. Architecture

### 4.1 Layers

```
┌───────────────────────────────────────────────┐
│ Presentation (Unity)                           │
│  UI screens · City view · Path drawing view    │
│  Non-AR camera adapter · AR adapter · Haptics  │
├───────────────────────────────────────────────┤
│ Application                                    │
│  GameFlow · LevelLoader · SaveService          │
│  ScorerService (Sentis) · HintEngine           │
├───────────────────────────────────────────────┤
│ Sim core  (pure C#, namespace AirSketch.Sim)   │
│  CityData · Pathing(A*) · Simulator · Scoring  │
│  Wind/Weather · Collision · Congestion         │
└───────────────────────────────────────────────┘
```

### 4.2 Hard rules for agents

1. **`AirSketch.Sim` must not reference `UnityEngine` types** except `System.Numerics`-style math you define yourself (own `Vec2` struct). This lets the same code generate ML training data and run in tests.
2. **Deterministic simulation:** fixed timestep (`dt = 0.02 s`), no `UnityEngine.Random`, no `Time.deltaTime` inside Sim. Use a seeded `System.Random`-style PRNG owned by the level.
3. **One formula, one place:** all scoring constants live in `ScoreConfig` (a ScriptableObject that serialises to JSON). The Python training code reads the same JSON.
4. **One feature extractor:** the 8-feature vector (section 8.3) is defined once in C#; Python reproduces it and a **golden-vector unit test** proves they match.
5. **AR and non-AR share everything except** (a) which camera/anchor shows the city and (b) how a touch becomes a map coordinate (`IPointerToMap` interface, two implementations).
6. No network code, no analytics SDKs, no `INTERNET` permission. Only `CAMERA` (AR) and `VIBRATE` permissions.
7. No per-frame allocations in `Update` (no LINQ, no `new List` per frame, no string concatenation for HUD every frame).
8. Every public Sim method that affects score has an **EditMode NUnit test**.

### 4.3 Suggested folder structure

```
Assets/
  _Game/
    Scripts/
      Sim/            // pure C#
        Core/         // Vec2, Cell, PRNG
        City/         // CityData, CityGenerator, Archetypes
        Pathing/      // AStar, PathSimplifier (RDP)
        Physics/      // Wind, Weather
        Scoring/      // ScoreConfig, CostFunction, FeatureExtractor
        Simulator/    // DroneState, Simulator, Collision, Congestion
      App/            // GameFlow, SaveService, LevelLoader, HintEngine, ScorerService
      View/           // CityView, PathLineView, DroneView, Warnings, Camera adapters
      UI/             // Screens, widgets, theme
      Platform/       // AndroidHaptics, ARBootstrap
    Levels/           // LevelDef JSONs / ScriptableObjects
    ML/               // scorer.onnx, norm.json, training data (gitignored if large)
    Art/ Audio/ Fonts/
  Tests/EditMode/
Tools/ml/             // Python: dataset → train → export
```

---

## 5. Game design

### 5.1 Objective
Guide every drone from its start pad to its goal pad without: entering a **no-fly zone**, hitting a **building**, colliding with **another drone**, or **running out of battery**, while maximising the **efficiency score**.

### 5.2 Core loop
1. Choose level → briefing (city, weather, drones, battery) → choose **AR / non-AR**.
2. **Planning phase:** draw one path per drone with a finger. Live feedback updates while drawing.
3. Optionally set per-drone **launch delay** (multi-drone levels).
4. Press **Launch**. **Simulation phase:** drones fly their paths at fixed cruise speed; warnings and haptics fire live.
5. **Results:** stars, score breakdown, A\* comparison, hints, retry/next.

### 5.3 Drawing rules
- Touch is projected onto the map plane → map coordinates (cells).
- Raw touch points are sampled when movement > 0.15 cell, then simplified with **Ramer–Douglas–Peucker (tolerance 0.5 cell)** to a polyline.
- The path must start inside the drone's start pad and end inside the goal pad; otherwise Launch is disabled.
- Undo (last stroke) and Clear are offered. Snapping the route to the A\* path is NOT offered (it would remove the challenge). There is no ghost-hint feature.

### 5.4 Fail conditions (score = 0, 0 stars)
No-fly zone entry · building collision · drone–drone collision · battery ≤ 0 before arrival.
Warnings begin *before* failure: low-battery at < 25 %, near-miss events, zone-proximity icons.

---

## 6. Level design

### 6.1 City generation (procedural, recognisable, reproducible)

Each city is an **archetype** (parameter set) + **landmark overlay** + **level seed**.

Pipeline (`CityGenerator`):
1. **Street skeleton** from archetype: perturbed grid, radial rings + spokes, or organic with diagonals.
2. **Blocks** are the cells between streets; fill each block with 1–4 building rectangles (random footprint inset, height for visuals only in this version).
3. **Landmark overlay** (hand-authored polygons, small): e.g. Cubbon Park + lakes (Bangalore), curved coastline (Mumbai), Étoile roundabout (Paris), river bend (London), Central Park + Manhattan grid rotated ~29° (NYC). These make the map recognisable.
4. **No-fly zones:** circles/rectangles with icons (airport, hospital, government, stadium).
5. **Start/goal placement** per drone with a minimum distance (per level table) and separation from other drones' pads.
6. **Validation:** run A\* for each drone with a safety margin; if unsolvable or the reference path is shorter than the minimum, re-roll the sub-seed (deterministic order).
7. Compute and cache **reference path and reference metrics** (`L_ref, T_ref, N_ref, E_ref`) at load (A\* on ≤ 100×100 cells is a few ms).

### 6.2 Full set — 10 levels

Battery capacity = `margin × E_ref`. Lower margin = less room for mistakes.

| # | City (archetype) | Drones | Map (cells) | Route length (≈ cells) | No-fly zones | Building density | Weather | Battery margin | What the level teaches |
|---|---|---|---|---|---|---|---|---|---|
| 1 | **Bangalore** (organic grid, parks, lakes) | 1 | 40×40 | 25–30 | 1 | Low | Clear | 2.0× | Drawing, battery basics |
| 2 | Mumbai (peninsula, coastline) | 1 | 50×50 | 35–40 | 2 | Low–Med | Breeze | 1.8× | No-fly zones, first wind |
| 3 | Delhi (radial + long axis) | 1 | 55×55 | 40–48 | 3 | Med | Breeze | 1.65× | Turns cost energy |
| 4 | Paris (radial star) | **2** | 60×60 | 40–50 | 3 | Med | Clear | 1.6× | Two drones, no sharing space |
| 5 | London (irregular, river) | 2 | 65×65 | 45–55 | 4 | Med | Wind | 1.5× | Headwind vs tailwind |
| 6 | Barcelona (chamfered grid) | 2 | 70×70 | 50–60 | 4 | Med–High | Wind | 1.45× | Congestion (shared segments) |
| 7 | Dubai (sparse towers, highways) | 2 | 75×75 | 55–65 | 5 | Med | Rain | 1.4× | Crossing paths, launch delay |
| 8 | Tokyo (dense, rail lines) | **3** | 85×85 | 60–70 | 6 | High | Wind | 1.35× | Three-way coordination |
| 9 | Hong Kong (dense, harbour split) | 3 | 90×90 | 65–75 | 7 | High | Rain | 1.3× | Bottleneck corridors |
| 10 | **New York** (Manhattan grid, Central Park) | 3 | 100×100 | 70–85 | 8 | High | Storm (strong wind) | 1.25× | Everything combined |

### 6.3 Five-level MVP cut

If time runs short, ship levels 1–5 of the full set (this matches the v2 PRD cut order). Level 5 uses the New York layout in this build so the Bangalore → New York arc survives.

| Level | City | Drones | Map (cells) | Weather | Battery margin | Notes |
|---|---|---|---|---|---|---|
| 1 | Bangalore | 1 | 40×40 | Clear | 2.0× | Tutorial feel |
| 2 | Mumbai | 1 | 50×50 | Breeze | 1.8× | Introduces zones + wind |
| 3 | Delhi | 1 | 55×55 | Breeze | 1.65× | Turns cost energy |
| 4 | Paris | 2 | 60×60 | Clear | 1.6× | Introduces second drone |
| 5 | **New York layout** (London in the full set) | 2 | 65×65 | Wind | 1.5× | Finale of the cut build |

Levels are data-driven (`LevelDef`). Level 5's definition carries an optional field `"cutBuildArchetype": "manhattan_grid_park"` that the loader uses only when the build flag `FIVE_LEVEL_CUT` is on; otherwise Level 5 stays London. Restoring the full set means adding the remaining JSON files and turning the flag off.

Real OSM maps are registered separately in the pure-Sim `RealMapLevelCatalog` as IDs 11–12, preserving procedural Levels 1–10 and leaving the existing level-select flow unchanged. `RealMapLoader` uses 5 m cells (500 × 900 m becomes 100 × 180 cells), rasterizes touched building cells as obstacles, retains meter-space OSM geometry for later rendering, and converts up to three largest park parts to conservative rectangular no-fly zones.

On the M2 macOS .NET test run, direct A* search at this resolution took 393.8/354.7 ms (Calm/Windy) for Electronic City and 213.6/155.6 ms for HSR Layout; not all searches met the 200 ms target. Keep 5 m for current map quality; if profiling requires a smaller search space, benchmark 8 m as a candidate (63 × 113 cells, about 64k heading states) before changing resolution or revalidating clearances.

### 6.4 `LevelDef` (static, read-only, shipped in the app)

```json
{
  "id": 1,
  "name": "Bangalore",
  "archetype": "organic_grid_parks",
  "seed": 1001,
  "mapSize": [40, 40],
  "drones": 1,
  "minRouteLength": 25,
  "noFlyZones": 1,
  "buildingDensity": 0.30,
  "weather": "clear",
  "batteryMargin": 2.0,
  "learnCardId": "learn_shortest_path"
}
```

---

## 7. Physics model (simple but believable)

All speeds are **fixed** (no variable-speed dynamics).

### 7.1 Constants (starting values, live in `ScoreConfig`/`PhysicsConfig`)
| Symbol | Meaning | Default |
|---|---|---|
| `v` | Cruise speed (fixed; wind does not change it) | 4 cells/s |
| `t_turn` | Time lost per turn | 0.25 s |
| `r_d` | Drone collision radius | 0.4 cell |
| `m_safe` | Near-miss margin around hazards | 0.6 cell |
| `d_sep` | Drone–drone near-miss distance | 2.0 cells |
| `e_d` | Energy per cell flown | 1.0 unit |
| `e_t` | Energy per 90° of turning | 1.5 units |

### 7.2 Wind energy
Wind has a fixed direction (unit vector `w`) per level and strength `W ∈ [0,1]`.
For a segment with heading `h`, the **tailwind component** is `τ = h · w` (+1 pure tailwind, −1 pure headwind).

- **Speed is not affected:** the drone always flies at the fixed cruise speed `v`. Segment time = `d / v`.
- Energy factor: `f_wind = clamp(1 − 0.35 · W · τ, 0.5, 1.6)` (headwind costs more, tailwind less)
- Segment energy: `e_d · d · f_wind · m_weather`

### 7.3 Deterministic lateral drift
Weather adds a lateral wind disturbance, and a proportional correction pulls the drone toward the current point on its drawn path. The path follower still advances at fixed speed; lateral position does not change scored path length, cruise time, or energy accounting.

The simulation uses the fixed timestep `dt = 0.02 s`. Gust phase comes from PCG32 seeded by the level seed, so identical level/path inputs produce identical drift. Calm has exactly zero drift. Collision and near-miss checks use the displaced position; each result records `MaxDrift`, the greatest distance from the drawn polyline. The proportional correction gain is `2 s⁻¹` in `PhysicsConfig`.

### 7.4 Weather presets
| Preset | Wind `W` | Energy multiplier `m_weather` | Drift speed (cells/s) | Drift direction | Gust amplitude (cells/s) | Gust period (s) |
|---|---:|---:|---:|---|---:|---:|
| Calm (`clear`) | 0.0 | 1.00 | 0.00 | — | 0.00 | — |
| Breezy (`breeze`) | 0.25 | 1.00 | 0.15 | (0, 1) | 0.04 | 4.0 |
| Windy (`wind`) | 0.5 | 1.05 | 0.30 | (0, 1) | 0.08 | 2.8 |
| Rain | 0.3 | 1.15 | 0.22 | (0, 1) | 0.07 | 3.2 |
| Storm | 0.8 | 1.30 | 0.55 | (0, 1) | 0.15 | 1.8 |

Drift direction is specified by the weather preset; the level wind direction and `W` continue to determine the existing energy effect. Visuals include rain particles (capped), a wind arrow + streaks on the HUD, and a darker tint for storm.

Reference planning adds calibrated wind margins to the existing obstacle clearance: Calm 0, Breezy 0.098, Windy 0.191, Rain 0.146, Storm 0.337 cells. A* and PrioritisedPlanner use the same margin for all drones. If a complete prioritized plan cannot be found, planning retries with half the wind margin and then zero; `UsedWindMargin` records the successful wind-margin component. The existing safety clearance is retained at every attempt.

### 7.5 Turn energy
Each polyline vertex with turn angle `θ > 25°` counts as a **turn** (`N += 1`) and costs `e_t · (θ / 90°)` energy and `t_turn` seconds.

### 7.6 Battery
`capacity = batteryMargin × E_ref`. Battery % = `1 − E_used / capacity`. Fail at ≤ 0 before arrival.

---

## 8. Scoring and the AI components

### 8.1 Metrics per drone (measured in the simulation)
`L` path length (cells) · `T` airborne flight time (s, launch delay excluded) · `N` turn count · `E` energy used.

### 8.2 Cost function (normalised so the reference path costs 1.0)

```
n_L = L / L_ref
n_T = T / T_ref                    // airborne time only (launch delay excluded)
n_N = (N + 1) / (N_ref + 1)        // +1 avoids divide-by-zero for straight routes
n_E = E / E_ref

Cost_drone = w1·n_L + w2·n_T + w3·n_N + w4·n_E

Penalties (level-wide):
P = p_near · (#near-miss events) + p_cong · congestionIndex

Cost_level = mean(Cost_drone over drones) + P
Efficiency = 100 · min(1, 1 / Cost_level)          // 0 if any fail condition
```

Default weights (sum = 1): `w1 = 0.40` (length), `w2 = 0.20` (time), `w3 = 0.15` (turns), `w4 = 0.25` (energy).
Penalty constants: `p_near = 0.10` per near-miss event, `p_cong = 0.15` × `congestionIndex ∈ [0,1]`.

`congestionIndex` = fraction of flight time during which (a) ≥ 2 drones are inside the same 8×8-cell block, or (b) two paths run within 1.5 cells of each other for more than 5 cells.

**Stars:** 1★ = completed with no failure · 2★ = efficiency ≥ 65 · 3★ = efficiency ≥ 85. (Tune after testing.)
Beating the reference (`Cost_level < 1`) caps the score at 100 but unlocks a "Beat the Algorithm" badge.

**Worked example (single drone):** `L=1.20, T=1.15, N=(7+1)/(4+1)=1.6, E=1.25` →
`0.4·1.20 + 0.2·1.15 + 0.15·1.6 + 0.25·1.25 = 0.48 + 0.23 + 0.24 + 0.3125 = 1.2625` → efficiency = `100/1.2625 ≈ 79.2` (2★).
One near-miss adds `0.10` → `1.3625` → `≈ 73.4`.

### 8.3 Path scorer (neural network — required)

**Purpose:** give instant live feedback while the player draws (before the full simulation), and predict failure risk.

**Live feedback contract:** warnings, path colours and metrics shown while drawing come from the same Sim rules as the full simulation (evaluated incrementally on the drawn polyline). The network only supplies the predicted efficiency and failure risk that drives the gauge needle. The final score is always the exact simulated score.

**Input features (8, normalised with mean/std stored in `norm.json`):**
1. `n_L` path length ratio
2. `n_N` turn ratio
3. `n_T` flight time ratio
4. `n_E` battery used ratio (energy / capacity)
5. closest distance to any hazard (cells)
6. predicted near-miss count
7. congestion index
8. wind alignment (mean tailwind component `τ` along the path)

**Outputs (2):** `efficiency` (0–100) and `failRisk` (0–1).

**Model:** MLP `8 → 32 → 16 → 2` (ReLU hidden layers, efficiency head scaled ×100 via sigmoid, risk head sigmoid). A few thousand parameters; inference < 1 ms.

**Training data (generated automatically by the simulator):**
- Unity Editor menu command / batch-mode script runs the Sim core on thousands of paths per level seed.
- Path sources: perturbed A\* paths, random waypoint paths, deliberately bad paths (wall-hugging, loops, too many turns).
- Labels: the **true** efficiency and fail flag from the full simulator.
- Export CSV → Python trains (80/10/10 split) → export ONNX + `norm.json`.

**Report these metrics:** MAE and R² for efficiency, accuracy/AUC for failRisk, inference latency on the Nothing Phone.

**Honest framing for the report/professor:** the exact score is computable by the simulator; the network is an **instant approximation** that also learns failure risk before the sim runs, enabling real-time feedback. The final result screen always shows the **exact simulated score**, not the network's guess.

**Integration:** `ScorerService` loads the ONNX as a Sentis model, runs on pointer-move at most every 100 ms and on pointer-up. Golden-vector test: Python and C# feature extractors must agree within 1e-4.

### 8.4 Baseline planner — A\*
- State = `(x, y, heading)` on the grid so turns can be penalised; 8 neighbours.
- Step cost uses the same ingredients as the scoring formula (distance, turn penalty, wind energy factor), with a clearance cost near hazards.
- Post-process with line-of-sight smoothing (string pulling) then RDP.
- **Multi-drone: prioritised planning.** Plan drone 1; treat its space-time positions as moving obstacles for drone 2; repeat for drone 3. Simple and explainable.
- Its metrics define `*_ref` and it is the "algorithm route" on the comparison screen.

### 8.5 RL agent (stretch — implement last)
- Unity ML-Agents, PPO, trained on the laptop (single drone, levels 1–3 first).
- Observations: ray-cast distances to hazards, relative goal vector, battery %, wind vector.
- Actions: discrete steering `{left, straight, right}` at fixed speed.
- Reward: progress toward goal, small step penalty, turn penalty, large negative on fail, bonus on arrival.
- Export ONNX → run with Sentis. Comparison screen shows three routes: **You / A\* / RL**.
- If it does not converge, drop it (cut order) — the project still meets all requirements.

### 8.6 Hint engine (rule-based, makes it educational)
For each cost component compute its **excess over the reference**: `excess_i = w_i · (n_i − 1)`.
Pick the largest positive excess (or the penalty term) and show a templated hint:

| Dominant term | Hint example |
|---|---|
| `n_L` | "Your route was 22 % longer than the shortest safe route. Cut corners where buildings allow." |
| `n_N` | "7 turns vs 4 for the algorithm. Each sharp turn costs time and battery." |
| `n_E` + headwind | "You flew into the wind for 60 % of the trip. Try the other side of the block." |
| near-miss | "Two near-misses. Leave at least a drone-width of clearance." |
| congestion | "Drones A and B shared a street. Spread routes or delay one launch." |

Each level unlocks a **Learn card** (shortest path ≠ cheapest path, turns cost energy, wind, separation, congestion, what A\* is).

---

## 9. Haptics (required)

`AndroidHaptics` static wrapper:
- Get `Vibrator` via `VibratorManager` on API 31+, else via `Context.getSystemService("vibrator")`.
- Use `VibrationEffect.createOneShot(ms, amplitude)` and `createWaveform(timings, amplitudes, -1)` (API 26+); check `hasAmplitudeControl()`, fall back to fixed-amplitude/`Handheld.Vibrate()`.
- Add `<uses-permission android:name="android.permission.VIBRATE"/>` via a custom Android manifest.
- Respect the **Haptics on/off** and **intensity** settings. Never vibrate in the editor (guard with `#if UNITY_ANDROID && !UNITY_EDITOR`).
- Rate-limit: no more than one pattern per 80 ms to avoid mush.

| Event | Pattern |
|---|---|
| UI button | 10 ms light tick |
| Path starts / ends | 15 ms tick |
| Near-miss | two short pulses (30–40–30 ms) |
| Zone / hazard proximity warning | repeating soft pulse while inside margin |
| Low battery (< 25 %) | slow double pulse every 2 s |
| Collision / fail | strong 200 ms burst + decaying tail |
| Level success | rising 3-step waveform |
| Star awarded | one tick per star as it pops |

---

## 10. UI/UX

### 10.1 Visual language
Neo-brutalist playful: cream background, **3–4 px black outlines**, **hard offset drop shadows** (no blur), chunky headings, **tilted sticker labels** (−3° to +4°), big rounded buttons with a press animation (shadow collapses), blue/green primary accents, amber/red for warnings. Icons: simple filled glyphs with black outline. Animations via DOTween: bouncy pop-ins, star spin, gauge needle overshoot.

### 10.2 Screen flow

```
Splash → Home ──► Level Select ──► Level Briefing ──► Gameplay ──► Results ──► Compare
          │            ▲                (AR/non-AR)        ▲            │          │
          ├─ Settings  └────────────── Next level ◄────────┴─ Retry ◄──┴──────────┘
          └─ Learn (cards)
```

1. **Home:** big Play button, Levels, Learn, Settings; animated drone doodle.
2. **Level Select:** stylised route map; level nodes show city name, stars, drone count icons, lock state. Bangalore → NYC progression visible.
3. **Briefing:** city card with mini-map preview, weather sticker, drone count, battery, **mode toggle: AR / 2D** (remembers last choice; AR disabled with explanation if unsupported), Start.
4. **AR placement sub-flow (AR only):** "Move your phone slowly" → plane detected highlight → tap to place city → pinch to scale / rotate → Confirm. "Switch to 2D" always available.
5. **Gameplay HUD:**
   - top: level name sticker, weather/wind arrow, pause
   - side: **efficiency gauge** (semicircle meter, needle, colour bands), live battery bars per drone
   - bottom: drone selector chips (colour-coded), Clear, Launch, delay slider (multi-drone)
   - on-map: coloured path, warning icons at problem points, start/goal pads
6. **Simulation:** drones animate; live warnings + haptics; speed control (1× / 2×); skip button.
7. **Results:** stars animate in; big efficiency number; **score breakdown bars** (Length, Time, Turns, Energy, Safety) each showing % vs reference with the weight shown on a sticker; best score; hints; buttons Retry / Next / Compare.
8. **Compare:** toggle overlays You / A\* (/ RL); side-by-side metric table; delta chips (green = you won, red = algorithm won).
9. **Settings:** default mode (AR/2D), haptics on/off + intensity, sound on/off, reset progress.

### 10.3 Efficiency visualisation spec
- **Gauge:** 0–100, bands red < 40, amber 40–65, green 65–85, blue 85–100. Needle updates from the ML scorer while drawing, snaps to exact score after simulation.
- **Path colouring per segment:** compute segment cost-density ratio `r` vs reference density. `r < 1.15` green, `< 1.5` amber, else red. Hazard proximity or violation forces red.
- **Warning icons (map-anchored sprites):** zone edge, near-miss, low-battery point (where battery crosses 25 %), collision burst.
- **Breakdown bars** use the same colour bands per component.

---

## 11. Data model (local storage)

### 11.1 Save file — `save.json` (in `Application.persistentDataPath`)

```json
{
  "schemaVersion": 1,
  "settings": {
    "defaultMode": "AR",
    "hapticsEnabled": true,
    "hapticsIntensity": 0.8,
    "soundEnabled": true
  },
  "levels": [
    {
      "levelId": 1,
      "unlocked": true,
      "completed": true,
      "bestScore": 84.6,
      "stars": 2,
      "bestCost": 1.18,
      "attempts": 5,
      "lastModeUsed": "2D",
      "beatAlgorithm": false,
      "bestPath": [[2.0, 3.5], [10.2, 8.1], [24.0, 22.5]]
    }
  ],
  "stats": { "totalFlights": 41, "totalStars": 12 }
}
```

### 11.2 Rules
- Load once at startup; keep an in-memory `SaveData`; write on level end and on settings change.
- **Atomic writes:** write `save.json.tmp`, then replace `save.json`. Keep a `save.json.bak`.
- If parsing fails, fall back to `.bak`, then to defaults. Never crash on a bad save.
- `schemaVersion` + a `Migrate()` method for future changes.
- Level **definitions** are static assets (read-only); only **progress** is saved.
- Unlock rule: level `n+1` unlocks when level `n` is completed (≥ 1★).

---

## 12. Multi-drone logic

- Each drone: id, colour, start pad, goal pad, path polyline, launch delay, battery state.
- All drones simulate **in lockstep** with the fixed timestep; each drone's position is a function of time along its path (distance = `v · (t − delay)`).
- **Collision checks per step:**
  - drone vs building / zone: **spatial hash grid** of hazard cells → O(1) lookup
  - drone vs drone: pairwise distance `< 2·r_d` (≤ 3 drones, trivial cost)
- **Near-miss events:** a hazard (or drone pair) within margin counts **once per entry**, not per frame.
- **Congestion:** as defined in 8.2, computed on a coarse 8×8-cell occupancy grid and a path-overlap test done once at launch.
- **Launch delay:** per-drone slider (0–5 s). It is the main strategic tool for crossing paths; the scorer includes it implicitly through near-miss and congestion features. Flight time `T` counts airborne time only (delay excluded), so delay is free and only near-misses and congestion give a reason to use it.
- No automatic avoidance — the player is the air-traffic planner. The A\* reference uses prioritised planning to produce a collision-free comparison.

---

## 13. Performance (target ≥ 30 FPS, aim 60, on a mid-range Nothing Phone)

- **Measure on a Release build on the device**, not in the editor. Use Unity Profiler (connected over USB), Frame Debugger, and Android GPU Inspector if needed.
- Combine city geometry into **one static mesh** per city (or static batching); use **one material** with vertex colours; single sprite atlas for UI/icons.
- Keep AR scene **< ~20k triangles**, no realtime shadows (use baked/blob shadows), no post-processing in AR.
- **Decouple sim from rendering:** fixed-timestep sim; render interpolates. Sim steps are cheap (≤ 3 drones).
- **Object pooling** for warning icons, particles, path line points.
- **Path drawing:** update a `LineRenderer` incrementally; simplify with RDP; cap points (~300). Run the ML scorer only every ≥ 100 ms.
- **Zero GC in Update:** pre-allocated lists/arrays, no LINQ, no per-frame string building (cache TMP strings; update text only when the displayed value changes).
- UI: separate canvases for static vs dynamic elements; disable Raycast Target on non-interactive graphics; avoid layout groups on live HUD elements.
- Rain/storm particles: hard cap (~150 particles), simple unlit material.
- `Application.targetFrameRate = 60`, `QualitySettings.vSyncCount = 0`; offer a "Battery saver (30 FPS)" option.
- Sentis: CPU backend, model < 100 KB, execute synchronously (< 1 ms); don't re-create tensors every call.
- Watch thermal throttling in AR sessions (camera + tracking is heavy); keep sessions short in testing and re-measure after 10 minutes.
- Build settings: IL2CPP, ARM64, stripping on, texture compression ASTC, max texture 1024 for most art.

---

## 14. Testing and development without relying on the phone

- **Sim core:** EditMode tests (A\* correctness, collision, cost formula, wind, near-miss counting, Calm golden output, MaxDrift bounds and ordering, determinism: same seed → same result).
- **Headless data generation:** Unity batch-mode script exporting CSV for training.
- **2D mode:** play inside the Unity Editor (mouse = finger) and in the Android Emulator for UI sanity.
- **AR:** use the AR Foundation **XR Simulation** in the Editor for plane detection logic; confirm on the real phone (emulators are unreliable for AR). Check ARCore support for the specific Nothing Phone model early and ensure *Google Play Services for AR* is installed.
- **Device:** USB debugging on, Android Build Support (SDK/NDK) via Unity Hub, install over USB.
- **Golden-vector test** for the feature extractor (C# vs Python).
- **Playtest checklist:** every level completable; every fail condition triggerable; haptics fire for each event; save survives app kill; AR → 2D fallback works; airplane mode = full functionality.

---

## 15. Acceptance criteria (definition of done)

1. App installs and runs fully **offline** on the Nothing Phone.
2. Player can choose AR or 2D at the start of every level; AR places the city on a real table and drawing works with the finger.
3. Levels 1–5 (MVP) playable end-to-end; levels 6–10 if built.
4. Fail conditions and warnings work; haptics fire for warnings, collision, success.
5. Efficiency score matches the formula in 8.2 (unit-tested) and the UI shows the breakdown.
6. ML scorer runs on-device in real time; report includes MAE/R² and latency.
7. A\* comparison screen works for 1–3 drones.
8. Save/load of progress, scores, settings works; corrupt save does not crash the app.
9. ≥ 30 FPS measured on the phone in both modes (record Profiler evidence for the report).
10. `CREDITS.md` lists all third-party assets and licences.
11. Same seed + same path always yields the same score (determinism test).

---

## 16. Instructions for AI coding agents (how to work on this repo)

- Work **one module at a time**; propose a short plan and the files you will touch before editing.
- Prefer small PR-sized commits with clear messages.
- Never put game logic inside MonoBehaviours if it belongs in `AirSketch.Sim`; MonoBehaviours only adapt Sim to Unity.
- When asked for a feature, check sections 2 (scope) and 4.2 (rules) first.
- Do not invent new scoring constants — read `ScoreConfig`. If a constant must change, change it there and update tests.
- When generating Unity-specific steps (scene setup, AR session config, build settings), give **numbered editor click-paths** because they cannot be done by script alone.
- Add or update tests with every change to Sim code.
- Do not add dependencies, network access, or permissions without asking.
- The v2 PRD is the source of truth for scope, fixed cruise speed, seeded weather drift and level data.
- If something here is ambiguous, ask one concise question before building.
