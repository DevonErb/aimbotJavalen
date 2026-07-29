using EvoLib;

namespace AimbotJavalen;

/// <summary>
/// Scores a posed template against a scene by normalized cross-correlation.
/// </summary>
/// <remarks>
/// NCC lies in [-1, 1] and is invariant to affine brightness changes, which is
/// required here because the generated scenes have a deliberate background
/// gradient. Plain SSD would chase the gradient instead of the signature.
/// </remarks>
public sealed class TemplateMatcher
{
    private readonly Scene _scene;
    private readonly SignatureTemplate _template;

    /// <summary>Template-space sampling step. Smaller is more accurate and slower.</summary>
    public double SampleStep { get; }

    /// <summary>NCC evaluations performed. This is the budget currency for Part 2.</summary>
    public long Evaluations { get; private set; }

    public TemplateMatcher(Scene scene, SignatureTemplate template, double sampleStep = 1.0)
    {
        _scene = scene;
        _template = template;
        SampleStep = sampleStep;
    }

    public double Ncc(Pose pose)
    {
        Evaluations++;

        // TODO-1: normalized cross-correlation of the posed template with the scene.
        //
        //   Walk template-local coordinates lx in [-W/2 - pad, +W/2 + pad] and
        //   ly likewise, stepping by SampleStep. For each sample:
        //
        //       t = _template.Intensity(lx, ly)
        //
        //       rotate and scale into scene coordinates:
        //           theta = pose.RotationDegrees * PI / 180
        //           sx = pose.X + pose.Scale * (lx*cos(theta) - ly*sin(theta))
        //           sy = pose.Y + pose.Scale * (lx*sin(theta) + ly*cos(theta))
        //
        //       s = _scene.Sample(sx, sy)      <- BILINEAR, already implemented
        //
        //   Accumulate sums, then:
        //       ncc = sum((t - tBar)*(s - sBar))
        //           / sqrt(sum((t - tBar)^2) * sum((s - sBar)^2))
        //
        //   Return 0.0 if either denominator term is ~0 (a uniform patch has no
        //   correlation to measure and would otherwise produce NaN).
        //
        // Use _scene.Sample, not nearest-neighbour indexing. Nearest-neighbour adds
        // a high-frequency staircase to the objective surface, creating spurious
        // local optima that will look exactly like an optimizer that will not
        // converge.
        //
        // Verify before going further: place the template in an empty, noiseless
        // scene at a known pose. Ncc at that pose must be 1.0 to floating-point
        // tolerance. If it is not, nothing downstream means anything.
        throw new NotImplementedException("TODO-1: TemplateMatcher.Ncc");
    }

    public void ResetCounter() => Evaluations = 0;

    /// <summary>Search bounds for the four pose genes, given a scene size.</summary>
    /// <remarks>
    /// Rotation is capped at 180 degrees because the rectangular signature is
    /// 180-degree symmetric — a pose at 200 degrees is identical to one at 20, and
    /// letting the optimizer explore the duplicate half doubles the search space
    /// for nothing. This is also why box-bounded mutation is safe here: without the
    /// symmetry argument you would have to wrap the rotation gene explicitly.
    /// </remarks>
    public static (double[] lo, double[] hi) Bounds(int width, int height)
        => (new[] { 0.0, 0.0, 0.6, 0.0 },
            new[] { (double)width, (double)height, 1.5, 180.0 });

    public static Pose ToPose(double[] genome) => new(genome[0], genome[1], genome[2], genome[3]);

    public static double[] ToGenome(Pose pose) => new[] { pose.X, pose.Y, pose.Scale, pose.RotationDegrees };
}

/// <summary>Result of one detection attempt.</summary>
public sealed record DetectionResult(
    Pose Best, double Score, long Evaluations, bool CorrectTarget, double CentreError, bool LockedOnDecoy);

/// <summary>
/// Coarse exhaustive grid search — the Part 1 baseline.
/// </summary>
/// <remarks>
/// Exists to be beaten, and more importantly to make the cost argument concrete:
/// run it at a coarse grid, count evaluations, then extrapolate to the resolution
/// you would actually need.
/// </remarks>
public sealed class ExhaustiveDetector
{
    private readonly TemplateMatcher _matcher;

    public double PositionStep { get; }
    public double ScaleStep { get; }
    public double RotationStep { get; }

    public ExhaustiveDetector(TemplateMatcher matcher, double positionStep = 4.0,
                              double scaleStep = 0.1, double rotationStep = 10.0)
    {
        _matcher = matcher;
        PositionStep = positionStep;
        ScaleStep = scaleStep;
        RotationStep = rotationStep;
    }

    public DetectionResult Detect(Scene scene)
    {
        // TODO-2: brute-force grid over (x, y, scale, rotation) at the configured
        // steps. Track the best NCC and its pose.
        //
        // Report _matcher.Evaluations. Then compute -- and put in your report --
        // how many evaluations a FINE grid would need: 1 px, 0.05 scale, 1 degree,
        // over a 256x256 scene. That number is the justification for everything in
        // Part 2, so state it explicitly rather than gesturing at it.
        throw new NotImplementedException("TODO-2: ExhaustiveDetector.Detect");
    }

    /// <summary>Grid size at the given resolution. For the Part 1 cost argument.</summary>
    public static long GridSize(int width, int height, double posStep, double scaleStep, double rotStep)
        => (long)Math.Ceiling(width / posStep)
         * (long)Math.Ceiling(height / posStep)
         * (long)Math.Ceiling(0.9 / scaleStep)
         * (long)Math.Ceiling(180.0 / rotStep);
}

/// <summary>
/// Evolutionary pose search: a 4-dimensional, multimodal, non-differentiable
/// continuous optimization problem, which is precisely what Projects 4, 5 and 9
/// built tools for.
/// </summary>
public sealed class EvolutionaryDetector
{
    private readonly TemplateMatcher _matcher;
    private readonly Scene _scene;

    /// <summary>Centre error below which a detection counts as correct (Step 5).</summary>
    public const double DetectionToleranceP = 5.0;

    public EvolutionaryDetector(TemplateMatcher matcher, Scene scene)
    {
        _matcher = matcher;
        _scene = scene;
    }

    /// <summary>Maximize NCC over the pose. Reuse your Project 4/5/9 optimizers here.</summary>
    public DetectionResult Detect(string algorithm, int budget, Rng rng)
    {
        // TODO-3: adapt your existing optimizers to this objective.
        //
        // The objective is 4-dimensional and MAXIMIZING:
        //     double Fitness(double[] genome) => _matcher.Ncc(TemplateMatcher.ToPose(genome));
        //
        // Bounds come from TemplateMatcher.Bounds(_scene.Width, _scene.Height).
        // Note the genes have wildly different scales -- x spans 0..256 while scale
        // spans 0.6..1.5 -- so a single mutation sigma across all four is wrong.
        // Either scale sigma per gene by that gene's range, or normalize the genome
        // to the unit hypercube and denormalize inside Fitness. Say which you did.
        //
        // Dispatch on `algorithm`: "ga" | "es" | "de" | "pso", delegating to your
        // Project 4, 5 and 9 implementations. Copy them in or add project
        // references -- either is fine, but state which in your report.
        //
        // Then score the result:
        //   centreError  = best.CentreDistance(_scene.TruePose)
        //   correct      = centreError <= DetectionToleranceP
        //   lockedOnDecoy = any decoy pose within DetectionToleranceP of `best`
        //
        // That last flag is the Step 6 measurement. A run that converges tightly
        // onto a decoy is not a failure of convergence -- the optimizer did its job
        // and found a real peak. It is a failure of the OBJECTIVE, which is why the
        // fix in Step 6 is a better discriminator rather than a better optimizer.
        throw new NotImplementedException("TODO-3: EvolutionaryDetector.Detect");
    }

    /// <summary>
    /// Fitness sharing for the niching variant in Step 6: penalize an individual by
    /// how crowded its neighbourhood is, so the population spreads across several
    /// peaks and can return the top <c>k</c> distinct candidates instead of one.
    /// </summary>
    public static double[] SharedFitness(double[][] genomes, double[] rawFitness, double shareRadius)
    {
        var shared = new double[rawFitness.Length];

        for (int i = 0; i < genomes.Length; i++)
        {
            double niche = 0.0;
            for (int j = 0; j < genomes.Length; j++)
            {
                double d = RealOps.EuclideanDistance(genomes[i], genomes[j]);
                if (d < shareRadius) niche += 1.0 - d / shareRadius;
            }
            shared[i] = niche > 0 ? rawFitness[i] / niche : rawFitness[i];
        }
        return shared;
    }
}
