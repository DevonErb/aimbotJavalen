using EvoLib;
using AimbotJavalen;

// ---------------------------------------------------------------------------
// Project 10 driver. COMPLETE — your work is Detection.cs (TODO-1..3) and
// Trajectory.cs (TODO-4, TODO-5).
//
//   dotnet run -- --generate --out ../data/scenes --scenes 50 --snr 10
//   dotnet run -- --stage detect --scene ../data/scenes/scene-007.pgm --algo de
//   dotnet run -- --stage plan --target-range 1200 --profile top
//   dotnet run -- --stage camera            (no TODOs needed: sensitivity table)
// ---------------------------------------------------------------------------

var opts = new Args(args);

if (opts.GetBool("generate", false))
{
    string sceneDir = opts.Get("out", "../data/scenes");
    int count   = opts.GetInt("scenes", 50);
    int width   = opts.GetInt("width", 256);
    int height  = opts.GetInt("height", 256);
    double snr  = opts.GetDouble("snr", 10.0);
    int clutter = opts.GetInt("clutter", 12);
    int decoys  = opts.GetInt("decoys", 3);
    int genSeed = opts.GetInt("scene-seed", 1000);
    opts.WarnAboutUnrecognized();

    Directory.CreateDirectory(sceneDir);

    for (int i = 0; i < count; i++)
    {
        var rng = new Rng(genSeed + i);
        var scene = Scene.Generate(width, height, rng, snr, clutter, decoys);

        string stem = Path.Combine(sceneDir, $"scene-{i:D3}");
        scene.SavePgm(stem + ".pgm");
        scene.SaveTruth(stem + ".truth");
    }

    Console.WriteLine($"wrote {count} scenes ({width}x{height}, SNR {snr} dB, " +
                      $"{clutter} clutter, {decoys} decoys) -> {Path.GetFullPath(sceneDir)}");

    // The Part 1 cost argument, computed rather than asserted.
    long coarse = ExhaustiveDetector.GridSize(width, height, 4.0, 0.1, 10.0);
    long fine   = ExhaustiveDetector.GridSize(width, height, 1.0, 0.05, 1.0);
    Console.WriteLine();
    Console.WriteLine($"exhaustive grid, coarse (4px, 0.10, 10deg): {coarse:N0} evaluations");
    Console.WriteLine($"exhaustive grid, fine   (1px, 0.05,  1deg): {fine:N0} evaluations");
    Console.WriteLine($"ratio fine/coarse: {(double)fine / coarse:N0}x");
    return 0;
}

string stage = opts.Get("stage", "detect").ToLowerInvariant();

// The camera sensitivity table needs no student code, so it runs from day one.
if (stage == "camera")
{
    int width  = opts.GetInt("width", 256);
    int height = opts.GetInt("height", 256);
    opts.WarnAboutUnrecognized();

    var cam = Camera.Default(width, height);
    Console.WriteLine($"camera: h={cam.HeightMetres} m  pitch={cam.PitchDegrees} deg  " +
                      $"vfov={cam.VerticalFovDegrees} deg  image={width}x{height}");
    Console.WriteLine();
    Console.WriteLine($"{"row",6}{"ground range (m)",22}{"m per pixel row",22}");

    for (int row = height / 2; row < height; row += height / 16)
    {
        double range = cam.GroundRange(row);
        double sens = cam.RangeSensitivity(row);
        Console.WriteLine($"{row,6}{(double.IsInfinity(range) ? "above horizon" : range.ToString("F2")),22}" +
                          $"{(double.IsInfinity(sens) ? "-" : sens.ToString("F3")),22}");
    }

    Console.WriteLine();
    Console.WriteLine("Note how sharply metres-per-pixel grows toward the horizon. That non-linearity");
    Console.WriteLine("is most of the detection contribution to the Step 11 error budget.");
    return 0;
}

int budget   = opts.GetInt("budget", 50_000);
int seeds    = opts.GetInt("seeds", 30);
int baseSeed = opts.GetInt("base-seed", 0);
string algo  = opts.Get("algo", "de").ToLowerInvariant();
string outDir = opts.Get("out", "results");

switch (stage)
{
    case "detect":
    {
        string scenePath = opts.Get("scene", "");
        if (string.IsNullOrEmpty(scenePath))
        {
            Console.Error.WriteLine("--scene is required for --stage detect.");
            return 1;
        }
        opts.WarnAboutUnrecognized();

        var scene = Scene.LoadPgm(scenePath);
        Console.WriteLine($"{Path.GetFileName(scenePath)}  {scene.Width}x{scene.Height}  " +
                          $"SNR={scene.SnrDb:F1} dB  decoys={scene.DecoyPoses.Count}");
        Console.WriteLine($"ground truth: {scene.TruePose}");
        Console.WriteLine($"algo={algo}  budget={budget}  seeds={seeds}");
        Console.WriteLine();

        Directory.CreateDirectory(outDir);

        var errors = new double[seeds];
        var scores = new double[seeds];
        int correct = 0, decoyLocks = 0;

        for (int s = 0; s < seeds; s++)
        {
            var matcher = new TemplateMatcher(scene, SignatureTemplate.Default);
            var detector = new EvolutionaryDetector(matcher, scene);

            DetectionResult r;
            try
            {
                r = algo == "exhaustive"
                    ? new ExhaustiveDetector(matcher).Detect(scene)
                    : detector.Detect(algo, budget, new Rng(baseSeed + s));
            }
            catch (NotImplementedException e)
            {
                Console.Error.WriteLine($"not implemented yet: {e.Message}");
                return 1;
            }

            errors[s] = r.CentreError;
            scores[s] = r.Score;
            if (r.CorrectTarget) correct++;
            if (r.LockedOnDecoy) decoyLocks++;

            if (algo == "exhaustive") break;   // deterministic; one run is enough
        }

        int n = algo == "exhaustive" ? 1 : seeds;
        Console.WriteLine($"centre error : {Summary.Describe(errors.Take(n).ToArray(), 3)} px");
        Console.WriteLine($"NCC score    : {Summary.Describe(scores.Take(n).ToArray(), 4)}");
        Console.WriteLine($"detected     : {correct}/{n}  (within {EvolutionaryDetector.DetectionToleranceP} px)");
        Console.WriteLine($"decoy locks  : {decoyLocks}/{n}");
        return 0;
    }

    case "plan":
    {
        double targetRange = opts.GetDouble("target-range", 1200.0);
        double targetAlt   = opts.GetDouble("target-alt", 0.0);
        string profile     = opts.Get("profile", "top").ToLowerInvariant();
        bool ridge         = opts.GetBool("ridge", true);
        opts.WarnAboutUnrecognized();

        var constraints = profile == "direct" ? FlightConstraints.Direct : FlightConstraints.TopAttack;
        if (ridge)
        {
            constraints = constraints with
            {
                ObstacleProfile = FlightConstraints.Ridge(0.5 * targetRange, 40.0, 0.15 * targetRange)
            };
        }

        Console.WriteLine($"profile={profile}  target range={targetRange} m  alt={targetAlt} m  " +
                          $"ridge={(ridge ? "yes" : "no")}");
        Console.WriteLine($"terminal angle band: [{constraints.MinTerminalAngle}, {constraints.MaxTerminalAngle}] deg");
        Console.WriteLine($"algo={algo}  budget={budget}  seeds={seeds}");
        Console.WriteLine();

        var planner = new TrajectoryPlanner();
        var misses = new double[seeds];
        var times = new double[seeds];
        var angles = new double[seeds];
        int feasible = 0;

        for (int s = 0; s < seeds; s++)
        {
            try
            {
                var (_, result) = planner.Optimize(targetRange, targetAlt, constraints, algo, budget,
                                                   new Rng(baseSeed + s));
                misses[s] = result.MissDistance;
                times[s] = result.FlightTime;
                angles[s] = result.TerminalAngleDegrees;
                if (result.Feasible) feasible++;
            }
            catch (NotImplementedException e)
            {
                Console.Error.WriteLine($"not implemented yet: {e.Message}");
                return 1;
            }
        }

        Console.WriteLine($"miss distance : {Summary.Describe(misses, 3)} m");
        Console.WriteLine($"flight time   : {Summary.Describe(times, 3)} s");
        Console.WriteLine($"terminal angle: {Summary.Describe(angles, 2)} deg");
        Console.WriteLine($"feasible      : {feasible}/{seeds}");
        return 0;
    }

    case "endtoend":
        Console.Error.WriteLine(
            "Stage 'endtoend' is yours to write (Step 11): detect -> Camera.ToGround -> plan -> simulate,\n" +
            "then decompose the error budget by re-planning against ground-truth coordinates.");
        return 1;

    default:
        Console.Error.WriteLine($"Unknown --stage '{stage}'. Use detect | plan | endtoend | camera.");
        return 1;
}
