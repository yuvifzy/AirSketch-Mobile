# Air Sketch: Product Requirements Document

Mobile Application Development · Draft v2 · November 2026

> v2 merges the original PRD (scope discipline, course requirements) with the technical blueprint (architecture, exact scoring maths, level data). Where the two disagreed, section 17 records the decision and the reason.

## 1. Overview

Air Sketch is a gamified Android app where the player designs flight paths for 1 to 3 drones across a small city. The player draws a route with a finger, either on a real table through AR or on a normal 2D screen. The app gives live feedback on efficiency, safety and energy use, then simulates the drones flying the route. An on-device neural network predicts the route's score and failure risk while the player draws, and an A\* route is shown beside the player's for comparison. It is a game on the surface and a simplified model of drone traffic management underneath (path planning, energy, wind, separation, congestion).

## 2. Goals and non-goals

**Goals**

- Working demo for the professor, with a written report.
- AR (mandatory) and ML (mandatory) clearly visible in the demo.
- Very gamified look and feel, with 10 levels of rising difficulty (5-level cut defined in section 4).
- Fully offline: no login, no server, no network permission.
- Mildly educational: the results screen explains why a route scored as it did.

**Non-goals (for now)**

- 3D altitude layers (planned for later).
- Accounts, leaderboards, online features.
- iOS support.
- Variable-speed flight dynamics; wind never changes the fixed cruise speed.

## 3. Audience and demo

- Primary audience: the professor (graded demo plus a report).
- Secondary: classmates playing it hands-on.
- Demo flow: open app → pick a level → choose AR or non-AR → draw path → watch simulation → see score and the algorithm's route side by side.

## 4. Gameplay

**Objective:** guide every drone from its start point to its end point without hitting a no-fly zone, colliding with a building or another drone, or running out of battery, while keeping the efficiency score high.

**Levels (full set)**

Battery capacity = margin × the reference path's energy. A smaller margin leaves less room for mistakes.

| Level | City (layout inspiration) | Drones | Map (cells) | No-fly zones | Weather | Battery margin | New idea |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | **Bangalore** (organic grid, parks, lakes) | 1 | 40×40 | 1 | Clear | 2.0× | Drawing, battery |
| 2 | Mumbai (peninsula, coast) | 1 | 50×50 | 2 | Breeze | 1.8× | Zones, first wind |
| 3 | Delhi (radial plus long axis) | 1 | 55×55 | 3 | Breeze | 1.65× | Turns cost energy |
| 4 | Paris (radial star) | 2 | 60×60 | 3 | Clear | 1.6× | Two drones |
| 5 | London (irregular, river) | 2 | 65×65 | 4 | Wind | 1.5× | Headwind vs tailwind |
| 6 | Barcelona (chamfered grid) | 2 | 70×70 | 4 | Wind | 1.45× | Congestion |
| 7 | Dubai (sparse towers, highways) | 2 | 75×75 | 5 | Rain | 1.4× | Crossing paths, launch delay |
| 8 | Tokyo (dense, rail lines) | 3 | 85×85 | 6 | Wind | 1.35× | Three-way coordination |
| 9 | Hong Kong (dense, harbour) | 3 | 90×90 | 7 | Rain | 1.3× | Bottleneck corridors |
| 10 | **New York** (Manhattan grid, Central Park) | 3 | 100×100 | 8 | Storm | 1.25× | Everything combined |

**Five-level cut (MVP):** levels 1 to 5 above (three single-drone levels, then two-drone levels). If the build is cut to five levels, Level 5 uses the New York layout as the finale so the Bangalore-to-New-York arc survives.

- Each level has different start and end points per drone.
- Maps are generated from a fixed seed per level, so they look random but are reproducible. Each city is an archetype (street pattern) plus a small hand-authored landmark overlay (for example Cubbon Park, the Marine Drive curve, the Étoile roundabout, Central Park) so it is recognisable. Layouts are simplified 2D, not exact copies.
- Every generated map is validated: an A\* route must exist with a safety margin, otherwise the sub-seed is re-rolled.
- Levels are data (`LevelDef` JSON), so adding levels 6 to 10 means adding files, not code.

**Fail conditions:** entering a no-fly zone, hitting a building, drone-to-drone collision, battery reaching zero before arrival.

## 5. Scoring

All path metrics are measured per drone in the simulation and normalised against the **reference path** (the A\* route), so the reference path costs exactly 1.0.

```
n_L = L / L_ref          (path length)
n_T = T / T_ref          (flight time, airborne only)
n_N = (N+1) / (N_ref+1)  (turn count; +1 avoids divide-by-zero)
n_E = E / E_ref          (energy used)

Cost_drone = w1·n_L + w2·n_T + w3·n_N + w4·n_E
Penalties  P = p_near × (number of near-miss events) + p_cong × congestionIndex
Cost_level = mean(Cost_drone over all drones) + P

Efficiency = 100 × min(1, 1 / Cost_level)       (0 if any fail condition)
```

- Default weights (sum to 1): w1 = 0.40 length, w2 = 0.20 time, w3 = 0.15 turns, w4 = 0.25 energy. Penalty constants: p_near = 0.10, p_cong = 0.15. All are tuned during testing and live in one config file.
- A turn is a path vertex with a turn angle above 25°.
- Stars: 1★ for completing without failure, 2★ at efficiency ≥ 65, 3★ at efficiency ≥ 85.
- Beating the reference route caps the score at 100 and awards a "Beat the Algorithm" badge.
- Worked example: n_L 1.20, n_T 1.15, n_N 1.6, n_E 1.25 gives cost 1.2625 and efficiency 79.2 (2★). One near-miss makes it 73.4.
- The results screen shows a breakdown bar for length, time, turns, energy and safety, each as a percentage of the reference.

## 6. Simulation

- Drones fly at **one fixed speed** (4 cells/s). Each turn costs a constant 0.25 s. Weather can push a drone laterally off the drawn path; a proportional path correction pulls it back. Calm has exactly zero drift. Collision and near-miss checks use the displaced position, and results report the largest distance from the drawn path (`MaxDrift`).
- The simulation is deterministic: fixed timestep (0.02 s), PCG32 gust phase seeded from the level seed, and no dependence on frame rate. The same path on the same level always gives the same result.
- **Collisions:** drone vs drone (centres closer than 0.8 cell), drone vs building, drone vs no-fly zone. Hazard lookups use a spatial grid.
- **Near-misses:** coming within a safety margin of a hazard (0.6 cell) or within 2 cells of another drone. Each entry counts once.
- **Congestion:** measured both as too many drones in one area (two or more drones in the same 8×8-cell block) and too many drones sharing one path segment (paths within 1.5 cells for more than 5 cells). `congestionIndex` is the fraction of flight time this holds, from 0 to 1.
- **Energy:** per segment, `1.0 × distance × wind factor × weather multiplier`, plus `1.5 × (turn angle ÷ 90°)` per turn.
- **Wind energy:** wind has a fixed direction per level and a strength W from 0 to 1. For a segment, the tailwind component τ runs from +1 (pure tailwind) to −1 (pure headwind). Wind factor = `clamp(1 − 0.35 · W · τ, 0.5, 1.6)`, so headwinds cost more energy and tailwinds cost less. This energy formula is unchanged by W1.
- **Weather presets:** presets retain their energy values and add deterministic lateral wind speed, direction, gust amplitude and period. Gusts use the level-seeded PCG32 stream; Calm/clear has zero speed and gust amplitude. Wind changes energy and lateral position, never cruise speed. Weather is also shown visually (rain particles, wind arrow).
- **Reference-path clearance:** A* and prioritised planning add a calibrated weather wind margin to the existing safety clearance, using the same margin for every drone. If the full margin yields no complete plan, retry with half and then zero wind margin; `UsedWindMargin` records the successful amount. Calm/clear adds zero, preserving its golden routes.
- **Launch delay (should have):** on multi-drone levels each drone can wait 0 to 5 seconds before launching. Flight time counts airborne time only, so delay is a free strategic tool for avoiding conflicts.
- **Live feedback:** warnings, path colours and metrics while drawing are computed by the **same simulation rules** as the full run. The neural network only adds the predicted efficiency and failure risk (section 8). The final score is always the exact simulated score.

## 7. AR mode

- The phone camera detects a flat horizontal surface (a table) using plane detection. No printed marker is needed.
- The city (buildings, no-fly zones, start and end points) is placed on that surface. The player can scale and rotate it before starting.
- The player draws the path with a finger on the screen; touches are projected onto the table plane.
- Before each level the player chooses **AR** or **non-AR** mode. Non-AR mode shows the same city from a top-down camera and is the fallback if AR is unsupported or fails.
- Drones then fly the path in AR on the table.
- Both modes use the **same city model and the same simulation**. Only the camera and the touch-to-map conversion differ.

## 8. ML and algorithm

| Component | Role | Notes |
| --- | --- | --- |
| **A. Path scorer (must have)** | Predicts efficiency and failure risk of a drawn path in real time | Small neural network; runs fully offline on the phone |
| **B. RL agent (stretch)** | Learns to fly its own route to compare against the player | Trained on a laptop, then exported |
| **Baseline algorithm** | A\* shortest-path route for comparison and for the reference metrics | Plain code, no training needed |

- **Why a neural network:** the exact score can only be computed after a full simulation. The scorer gives an instant estimate while the player is still drawing, and it predicts the chance of failure before the drone flies. The exact simulation still decides the final result.
- **Training data:** generated automatically by the simulator. Thousands of paths per level (perturbed A\* routes, random routes, deliberately bad routes) are run and labelled with their true efficiency and fail flag.
- **Pipeline:** train in Python (PyTorch) → export to ONNX → run on the phone with Unity Sentis (called Inference Engine in newer Unity 6 versions; check the package name). The RL agent uses Unity ML-Agents (PPO).
- **Scorer inputs (8, normalised):** length ratio, turn ratio, time ratio, battery used, closest distance to hazards, near-miss count, congestion, wind alignment.
- **Scorer outputs (2):** efficiency from 0 to 100, and failure risk from 0 to 1.
- **Model size:** about 8 → 32 → 16 → 2 with ReLU layers, a few thousand parameters, under 1 ms per prediction.
- **Consistency:** the input features are defined once in C#; the Python training code reproduces them, and a test checks the two agree.
- **A\* baseline:** searches over position and heading so turns can be penalised, using the same cost ingredients as the score. For several drones it plans one drone at a time and treats earlier drones' routes as moving obstacles.
- **Report metrics:** MAE and R² for efficiency, accuracy for failure risk, and prediction latency on the phone.

## 9. Feedback and UI/UX

- Live **efficiency meter** (semicircle gauge with colour bands), **coloured path** (green efficient, amber costly, red failing) and **warning icons** at problem spots (zone edge, near-miss, low battery, collision).
- **Haptics** (must have) on UI taps, warnings, near-misses, low battery, collisions, success and each star awarded. Haptics can be switched off or turned down in Settings.
- **Hints:** after each run the app finds the cost term that exceeded the reference the most and shows a short plain-language tip (for example "7 turns vs 4 for the algorithm"). Each level also unlocks a short "learn card".
- After each run, a comparison screen shows the player's route, the algorithm's route and the stats side by side.
- **Screen flow:** Splash → Home → Level Select → Level Briefing (AR/2D choice) → Gameplay → Results → Compare, plus Settings and Learn.
- **Visual style:** very gamified and playful, inspired by the Air Sketch web mockup: warm cream background, thick black outlines with hard offset shadows, bold chunky headings, tilted label stickers, bright blue and green accents, big buttons. The palette and fonts follow the mockup's feel rather than copying it exactly.

## 10. Data and storage

- Local storage only (one JSON file on the device, written safely with a backup copy).
- Saved: level progress and unlock state, best score, stars and attempts per level, settings (default AR or non-AR mode, haptics on/off and strength, sound on/off).
- Level definitions ship with the app as read-only data; only progress is saved.
- A corrupt save falls back to the backup and then to defaults; it never crashes the app.
- No login, no network.

## 11. Non-functional requirements

- Minimum 30 FPS on the demo phone, measured on a release build (target 60).
- Works fully offline, including ML scoring.
- Android with AR support (ARCore requires Android 7.0 / API 24 or higher).
- Must run on the team's available test phone (a Nothing phone, model to be confirmed against Google's ARCore supported-device list).
- Only the camera and vibration permissions are requested.

## 12. Tech stack and architecture

- **Engine:** Unity 6 LTS (C#), URP.
- **AR:** AR Foundation with the ARCore plugin.
- **ML:** PyTorch for training; ONNX; Unity Sentis for on-device inference; ML-Agents for the stretch RL agent.
- **Pathfinding baseline:** A\* implemented in C#.
- **Storage:** JSON in the app's persistent data folder.
- **Haptics:** Android vibration through a small C# wrapper (VibrationEffect, with a fallback for devices without amplitude control).
- **UI:** uGUI with TextMeshPro; DOTween for animation. Assets are free or CC0.
- **Tools:** Android Studio (SDK and device tools), Git for version control. Development uses free-tier and student-plan AI coding assistants.
- **Architecture:** a pure C# **simulation core** (city, pathing, physics, scoring, collisions) with no Unity dependencies, wrapped by an application layer (game flow, save, scorer service, hints) and a presentation layer (UI, city view, camera adapters, haptics). The same core generates the ML training data in batch mode and is covered by unit tests.

## 13. Scope control

**Must have (MVP):** non-AR 2D mode, AR mode, levels 1 to 5, simulation, scoring, ML path scorer, A\* comparison, haptics, local save, gamified UI.

**Should have:** levels 6 to 10, wind and weather presets, congestion scoring, launch delay, hints and learn cards.

**Stretch:** RL agent route, practice mode with random seeds, replay of the best run.

**Cut order if time runs out:** (1) RL agent, (2) levels 6 to 10, (3) weather variety, (4) hints and learn-card polish. AR, the ML scorer, haptics, the A\* comparison and offline operation are never cut.

## 14. Build order (priority sequence, no dates)

1. Unity project, Android build running on the phone, and an AR plane-detection test (the riskiest part, done first).
2. Simulation core with unit tests: city, drawing, drone movement, collisions, battery.
3. Levels 1 to 3 playable in 2D mode, with the scoring formula and haptics.
4. AR mode on the table using the same city and simulation.
5. Live feedback (gauge, path colours, warning icons) and the gamified UI.
6. A\* baseline, training-data generation, ML path scorer, comparison screen.
7. Levels 4 and 5 (two drones), then levels 6 to 10 if time allows.
8. Wind and weather, congestion, launch delay, hints.
9. Device testing, performance measurement, bug fixes, report and demo preparation.
10. RL agent only if everything above is finished.

## 15. Testing and acceptance criteria

1. The app installs and runs fully offline on the demo phone.
2. The player can choose AR or 2D before every level; AR places the city on a real table and finger drawing works.
3. Levels 1 to 5 are playable from start to finish; levels 6 to 10 if built.
4. Every fail condition can be triggered, and warnings and haptics fire for each event.
5. The efficiency score matches section 5 (unit-tested) and the breakdown is shown.
6. The ML scorer runs on the phone in real time; the report includes MAE, R² and latency.
7. The A\* comparison screen works for one, two and three drones.
8. Save and load of progress, scores and settings works; a corrupt save does not crash the app.
9. At least 30 FPS in both modes, with profiler evidence kept for the report.
10. Same seed and same path always gives the same score (determinism test).

## 16. Risks

- **AR is the riskiest part:** test on the real phone before building anything else on top of it.
- **Three-drone simulation and ML on a phone:** keep the scorer model small and the simulation fixed-step to hold 30 FPS.
- **Scorer adds little over the exact formula:** frame its value as instant feedback and failure-risk prediction, and always show the exact score at the end.
- **Free AI tool limits:** use the student coding assistant as the main tool and free chat models as backups; do manual Unity editor setup by hand.
- **Tight deadline:** follow the cut order rather than adding features.
- **Team is mostly solo:** keep tasks small and commit to Git often.

## 17. Decisions made in v2 (changes from v1)

| Topic | v1 PRD | Blueprint | v2 decision and reason |
| --- | --- | --- | --- |
| Wind effect | Energy only, set speeds | Changed ground speed and added sideways drift | **W1 update:** fixed cruise speed and energy formula are retained; weather presets add deterministic lateral drift, with Calm at exactly zero |
| Five-level cut | Levels 1 to 5 | Levels 1, 2, 4, 7, 10 | **Levels 1 to 5**, with Level 5 using the New York layout in the cut build |
| Live feedback | Same rules as full simulation | Neural network drove the meter | **Same rules for everything; the network adds a prediction** |
| Efficiency reference | "Best-known cost" | Fixed A\* cost | **Fixed A\* reference**, capped at 100, with a badge for beating it |
| Scorer outputs | Efficiency only | Efficiency and failure risk | **Both outputs** |
| Stars | Score thresholds | 1★ for any completion | **1★ for completion**, then thresholds |
| Cities 2 to 9 | Open | Chosen | **Chosen** (table in section 4); easy to swap |
| Timeline | Four-week table | None | **Priority sequence without dates** |
| Architecture | Not specified | Pure simulation core, shared city model | **Adopted** |
| Launch delay, hints, learn cards | Not present | Added | **Added as should-have** |

## 18. Open items

- Exact Nothing phone model and ARCore support check.
- Final scoring weights, thresholds and physics constants (tuned in testing).
- Whether to keep the chosen cities for levels 2 to 9.
- Report format and submission date from the professor.
