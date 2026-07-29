# Project 10 — Final Project: Evolutionary Computing Target Acquisition and Trajectory Planning

| | |
|---|---|
| **Purpose** | Integrate the whole course into one pipeline: evolutionary image registration, constrained trajectory optimization, and a scored simulated engagement. |
| **Due** | end of week 21 (proposal week 19, demo week 22) |
| **Points** | 300 (double weight — this is the final project) |
| **Language** | C# / .NET 10 |

---

## Scope and framing

This is a **simulation exercise on synthetic imagery**, modelled loosely on the
publicly documented *concept of operations* of a fire-and-forget guided munition
(imaging seeker, lock-on before launch, selectable direct or top-attack flight
profile). Nothing here touches real hardware, real sensor data, or real
geography.

Concretely, what you build is:

1. a **generated grayscale scene** containing abstract "thermal" signatures —
   rectangles and blobs with characteristic intensity profiles — plus clutter and
   noise;
2. an **evolutionary image-registration** stage that recovers the pose
   (position, scale, rotation) of a template within that scene;
3. a **constrained trajectory optimizer** that plans a flight path to the
   recovered coordinates subject to clearance and terminal-angle constraints;
4. a **scored simulation** reporting miss distance.

Stages 2 and 3 are the graded evolutionary computing content, and both are
standard, well-published problems in their own right — GA-based image
registration goes back to the early 1990s, and constrained trajectory
optimization is a textbook application of the methods from Projects 4, 5, 7 and 9.
The targeting scenario is the framing that ties them together; the algorithms are
the assignment.

## Resources

- Your Projects 4, 5, 7 and 9 — you will reuse the real-valued optimizers directly
- Eiben & Smith, ch. 13 (constraints) and ch. 12 (multi-objective)
- Zitzler & Thiele (1999), "Multiobjective Evolutionary Algorithms" — for the
  Pareto stage in Part 3
- Any introductory text on projectile motion with quadratic drag

---

## Background

### Part 1 — The sight picture

`SightPicture.cs` (given) generates a scene as a `double[,]` of intensities in
`[0,1]`:

- a smooth background gradient (sky-to-ground falloff);
- **clutter**: randomly placed warm blobs of varying size, some deliberately close
  in size and intensity to a real signature;
- **target signatures**: rotated rectangles with a hot core and a soft edge
  falloff, at a known ground-truth pose;
- additive Gaussian sensor noise at a configurable SNR.

Scenes are written as **PGM (P2)** files, which any image viewer opens and which
require no library to write. Ground truth for every scene is written alongside as
JSON-ish text so your detector can be scored automatically.

The generator is seeded, so `--scene-seed 7` always produces exactly the same
scene. Keep a held-out set of scene seeds you never tune on.

### Part 2 — Detection as an optimization problem

Given a template `T` and a scene `S`, find the pose `θ = (x, y, scale, rotation)`
maximizing normalized cross-correlation:

```
NCC(θ) = Σ (T'ᵢ − T̄')(Sᵢ − S̄) / √( Σ(T'ᵢ − T̄')² · Σ(Sᵢ − S̄)² )
```

where `T'` is the template transformed by `θ` and the sums run over the template
footprint. NCC is in `[−1, 1]` and is invariant to affine changes in brightness,
which matters because your scene generator varies background intensity.

This is a **continuous, multimodal, non-differentiable** objective with a great
many local optima — clutter blobs produce genuine secondary peaks. That is exactly
the problem class Projects 4, 5 and 9 built tools for, and exhaustive search is not
viable: at 1° rotation and 0.05 scale resolution over a 256×256 scene, the grid has
roughly 2×10⁸ points.

### Part 3 — Trajectory planning as a constrained problem

Recover a ground position from the detected image pose using the pinhole camera
model in `Camera.cs` (given: known height, pitch, and field of view over a flat
ground plane), then plan a flight path to it.

The flight model (given, in `Trajectory.cs`) integrates 2D motion in the
range–altitude plane with gravity and quadratic drag, under a simple guidance law.
Your genome specifies the profile:

| Gene | Range | Meaning |
|---|---|---|
| `launchElevation` | 0 … 60° | initial elevation |
| `boostDuration` | 0.1 … 2.0 s | boost phase length |
| `climbAngle` | 0 … 80° | midcourse climb command |
| `diveRange` | 0.1 … 0.9 | fraction of range at which the dive begins |
| `terminalAngle` | 10 … 90° | commanded terminal impact angle |

Constraints — all of which make this a Project 7 problem, not a Project 4 one:

- **Clearance**: the path must stay above a given terrain/obstacle profile.
- **Terminal angle**: for a top-attack profile, impact angle must exceed a
  threshold (steeper is the whole point of the profile).
- **Energy**: total commanded manoeuvre effort is bounded.
- **Flight time**: bounded above.

Objective: minimize miss distance. With the constraints handled by whichever of
the four Project 7 methods you justify.

Part 3's final stage asks for the **Pareto front** over (miss distance, flight
time), because these genuinely trade off — a steeper top-attack profile takes
longer and gives a better terminal angle.

---

## Project

### Part 1 — Scene generation and baseline detection (60 pts)

1. Read `SightPicture.cs` and `Camera.cs`. Generate the standard scene set:
   `dotnet run -- --generate --out ../data/scenes`.

2. **Implement `TemplateMatcher.Ncc`** (`TODO-1`): normalized cross-correlation of
   a posed template against the scene.

3. **Implement `ExhaustiveDetector`** (`TODO-2`): a coarse grid search, as the
   baseline. Report its evaluation count and wall-clock time on a 256×256 scene at
   a coarse grid, then extrapolate to the fine grid and state why fine exhaustive
   search is not an option.

### Part 2 — Evolutionary detection (100 pts)

4. **Implement `EvolutionaryDetector`** (`TODO-3`) over the 4-parameter pose. Use
   your Project 4 real-coded GA, your Project 5 ES, and your Project 9 DE and PSO —
   all four, at equal evaluation budget.

5. **Detection accuracy.** Over 50 held-out scene seeds at SNR ∈ {20, 10, 5, 2} dB:
   report pose RMSE against ground truth, **detection rate** (centre within 5 px
   of truth), and mean evaluations to first detection. 4 algorithms × 4 SNR levels.

6. **The clutter problem.** Generate scenes with `--decoys 5` — clutter blobs
   deliberately sized and shaped near the real signature. Report false-positive
   rate: runs converging to a decoy rather than the target. Then improve on it,
   using one of:
   - a **niching / fitness-sharing** GA that returns the top *k* distinct peaks
     rather than one, leaving the final choice to a secondary test;
   - a **neuroevolved discriminator** — evolve a small MLP's weights (reusing your
     Project 5 ES) on the extracted patch to score target-vs-decoy.

   Report the improvement, with the false-positive rate before and after.

### Part 3 — Trajectory planning (100 pts)

7. **Implement `TrajectoryPlanner.Simulate`** (`TODO-4`): integrate the flight
   model for a given genome and return the path, miss distance, impact angle,
   flight time, and per-constraint violations.

8. **Implement `TrajectoryPlanner.Optimize`** (`TODO-5`): optimize the 5-gene
   genome against a target position under all four constraints. Handle constraints
   with a Project 7 method of your choice — and justify the choice against at least
   one alternative you tested.

9. **Profile comparison.** For 20 target positions spanning the engagement
   envelope, optimize both a direct profile (`terminalAngle` bounded ≤ 30°) and a
   top-attack profile (`terminalAngle` ≥ 60°). Report miss distance, flight time,
   and terminal angle for each, and identify the range band where the direct
   profile stops being feasible under the clearance constraint.

10. **Pareto front.** For one representative target, produce the (miss distance,
    flight time) Pareto front using NSGA-II-style non-dominated sorting, or by
    scalarizing with 20 weight settings if you prefer. Plot it and mark the knee.

### Part 4 — Integration and report (40 pts)

11. **End-to-end.** For 20 held-out scenes: detect, project to ground coordinates,
    plan, simulate, score. Report end-to-end hit rate (miss distance < 1 m) and,
    critically, **the error budget** — how much of the final miss comes from
    detection error versus planning error versus integration error. Decompose it by
    re-running the planner on ground-truth coordinates and comparing.

12. **Report** (`report.pdf`, 10–14 pages) plus a 10-minute demo. Required content:
    - the Part 2 algorithm comparison table with your recommendation;
    - the clutter/false-positive result, before and after;
    - the profile comparison and the feasibility boundary;
    - the Pareto front;
    - the **error budget decomposition** — this is the part that most clearly
      separates a good submission from a merely working one;
    - a section on failure modes: give three scenes where the pipeline fails and
      explain each.

---

## Input / output specification

```
dotnet run -- --generate --out ../data/scenes --scenes 50 --snr 10 --decoys 3
dotnet run -- --stage detect --scene ../data/scenes/scene-007.pgm --algo de --seeds 30
dotnet run -- --stage plan --target-range 1200 --target-alt 0 --profile top --seeds 30
dotnet run -- --stage endtoend --scenes ../data/scenes --seeds 20
```

| Flag | Default | Meaning |
|---|---|---|
| `--generate` | `false` | write scenes + ground truth, then exit |
| `--stage` | `detect` | `detect`, `plan`, `endtoend` |
| `--scene` | — | path to a `.pgm` scene |
| `--algo` | `de` | `ga`, `es`, `de`, `pso`, `exhaustive` |
| `--snr` | `10` | scene SNR in dB |
| `--decoys` | `3` | near-signature clutter blobs |
| `--profile` | `top` | `direct` or `top` |
| `--budget` | `50000` | evaluations per run |
| `--seeds` | `30` | independent runs |

## Rubric

| Item | Pts |
|---|---|
| NCC correct (verified against a known-pose scene) | 20 |
| Exhaustive baseline + cost argument | 20 |
| Evolutionary detector, all four optimizers | 40 |
| Step 5 accuracy study across SNR | 30 |
| Step 6 clutter mitigation with measured improvement | 30 |
| Trajectory simulation correct | 25 |
| Constrained optimization + justified handler choice | 35 |
| Step 9 profile comparison and feasibility boundary | 25 |
| Step 10 Pareto front | 25 |
| Step 11 end-to-end and error budget | 30 |
| Report and demo | 20 |
| **Total** | **300** |

## Hints

- **Verify NCC on a trivial case first.** Place the template into an empty scene at
  a known pose with no noise. `NCC` at that pose must be 1.0 to within floating
  point. If it is not, everything downstream is measuring noise.

- **Bilinear interpolation matters.** Rotating and scaling a template needs
  sub-pixel sampling. Nearest-neighbour introduces a jagged, high-frequency
  component into the objective that creates spurious local optima — you will spend
  a long time blaming your optimizer for an interpolation bug.

- **Rotation is periodic.** A pose at 0° and 360° are the same point in search
  space, and standard box-bounded mutation does not know that. Either wrap the
  rotation gene explicitly, or restrict the range to the template's symmetry (a
  rectangle is 180°-symmetric, so 0–180° suffices).

- **Detection is genuinely multimodal.** Expect a mutation-only hill climber to
  land on a clutter blob regularly. That is the finding, not a bug — it motivates
  Step 6.

- **Integrate the trajectory with fixed small steps** (`dt = 0.001 s`) and verify
  against the closed-form drag-free solution before enabling drag. An integration
  bug looks exactly like an optimizer that will not converge.

- **The error budget in Step 11 is the most valuable thing in this project.** A
  pipeline that reports "83% hit rate" tells the reader nothing actionable. One
  that reports "83%, of which the misses are 70% detection error at low SNR and 30%
  planner constraint violations near maximum range" tells them exactly what to fix
  next. Budget time for it.

- Reuse your earlier code rather than rewriting. If your Project 9 DE is solid,
  detection is a 20-line adapter over it. That reuse is deliberate — it is the
  point of having built a representation-agnostic library in Project 1.
