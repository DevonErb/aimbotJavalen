namespace EvoLib;

/// <summary>
/// Standard continuous benchmark functions, all stated as <b>minimization</b>
/// problems with a known global optimum of 0.
/// </summary>
/// <remarks>
/// These are the classic test bed for real-valued EAs, and each one is here to
/// punish a specific weakness:
/// <list type="bullet">
///   <item><b>Sphere</b> — unimodal, separable, convex. If your algorithm cannot
///         solve this, it is broken, not merely weak.</item>
///   <item><b>Rosenbrock</b> — unimodal but with a curved, extremely narrow valley.
///         Separable per-gene mutation makes almost no progress along it.</item>
///   <item><b>Rastrigin</b> — highly multimodal on a regular lattice of local
///         optima. Punishes low diversity and greedy selection.</item>
///   <item><b>Ackley</b> — a nearly flat outer region surrounding a deep central
///         basin. Punishes algorithms that need a fitness gradient to get started.</item>
///   <item><b>Griewank</b> — the product term couples all dimensions, so it gets
///         *easier* as dimensionality rises. A good reminder that "harder function"
///         is not a property independent of d.</item>
///   <item><b>Schwefel</b> — global optimum sits near a bound, far from the second
///         best basin. Punishes anything that assumes the optimum is central.</item>
/// </list>
/// Wrap in <see cref="Minimized{TGenome}"/> before handing to a selection operator.
/// </remarks>
public static class Benchmarks
{
    /// <summary>f(x) = sum(x_i^2). Optimum 0 at the origin. Recommended box [-5.12, 5.12].</summary>
    public static double Sphere(double[] x)
    {
        double s = 0.0;
        foreach (var xi in x) s += xi * xi;
        return s;
    }

    /// <summary>
    /// Rosenbrock's valley. Optimum 0 at (1,1,...,1). Recommended box [-5, 10].
    /// </summary>
    public static double Rosenbrock(double[] x)
    {
        double s = 0.0;
        for (int i = 0; i < x.Length - 1; i++)
        {
            double a = x[i + 1] - x[i] * x[i];
            double b = 1.0 - x[i];
            s += 100.0 * a * a + b * b;
        }
        return s;
    }

    /// <summary>
    /// Rastrigin. Optimum 0 at the origin. Recommended box [-5.12, 5.12].
    /// Roughly 10^d local optima, which is the point.
    /// </summary>
    public static double Rastrigin(double[] x)
    {
        double s = 10.0 * x.Length;
        foreach (var xi in x) s += xi * xi - 10.0 * Math.Cos(2.0 * Math.PI * xi);
        return s;
    }

    /// <summary>Ackley. Optimum 0 at the origin. Recommended box [-32.768, 32.768].</summary>
    public static double Ackley(double[] x)
    {
        int d = x.Length;
        double sumSq = 0.0, sumCos = 0.0;

        foreach (var xi in x)
        {
            sumSq += xi * xi;
            sumCos += Math.Cos(2.0 * Math.PI * xi);
        }

        return -20.0 * Math.Exp(-0.2 * Math.Sqrt(sumSq / d))
               - Math.Exp(sumCos / d)
               + 20.0 + Math.E;
    }

    /// <summary>Griewank. Optimum 0 at the origin. Recommended box [-600, 600].</summary>
    public static double Griewank(double[] x)
    {
        double sum = 0.0, prod = 1.0;
        for (int i = 0; i < x.Length; i++)
        {
            sum += x[i] * x[i] / 4000.0;
            prod *= Math.Cos(x[i] / Math.Sqrt(i + 1));
        }
        return sum - prod + 1.0;
    }

    /// <summary>
    /// Schwefel 2.26, shifted so the optimum is 0 at (420.9687, ...).
    /// Recommended box [-500, 500].
    /// </summary>
    public static double Schwefel(double[] x)
    {
        double s = 0.0;
        foreach (var xi in x) s += xi * Math.Sin(Math.Sqrt(Math.Abs(xi)));
        return 418.9828872724338 * x.Length - s;
    }

    /// <summary>Name, function, search box, and optimum location for each benchmark.</summary>
    public sealed record Spec(string Name, Func<double[], double> F, double Lo, double Hi, double OptimumValue, Func<int, double[]> OptimumPoint);

    public static readonly Spec SphereSpec =
        new("Sphere", Sphere, -5.12, 5.12, 0.0, d => new double[d]);

    public static readonly Spec RosenbrockSpec =
        new("Rosenbrock", Rosenbrock, -5.0, 10.0, 0.0, d => Enumerable.Repeat(1.0, d).ToArray());

    public static readonly Spec RastriginSpec =
        new("Rastrigin", Rastrigin, -5.12, 5.12, 0.0, d => new double[d]);

    public static readonly Spec AckleySpec =
        new("Ackley", Ackley, -32.768, 32.768, 0.0, d => new double[d]);

    public static readonly Spec GriewankSpec =
        new("Griewank", Griewank, -600.0, 600.0, 0.0, d => new double[d]);

    public static readonly Spec SchwefelSpec =
        new("Schwefel", Schwefel, -500.0, 500.0, 0.0, d => Enumerable.Repeat(420.9687, d).ToArray());

    /// <summary>The standard six, in roughly increasing order of difficulty.</summary>
    public static readonly Spec[] All =
    {
        SphereSpec, RosenbrockSpec, RastriginSpec, AckleySpec, GriewankSpec, SchwefelSpec
    };

    public static Spec ByName(string name)
        => All.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
           ?? throw new ArgumentException(
               $"Unknown benchmark '{name}'. Known: {string.Join(", ", All.Select(s => s.Name))}");
}

/// <summary>
/// Adapts a <see cref="Benchmarks.Spec"/> into an <see cref="IProblem{T}"/> over
/// real-valued genomes. Reports as minimization; wrap in <see cref="Minimized{T}"/>
/// before use with selection operators.
/// </summary>
public sealed class RealFunctionProblem : IProblem<double[]>
{
    private readonly Benchmarks.Spec _spec;

    public int Dimensions { get; }
    public double Lo => _spec.Lo;
    public double Hi => _spec.Hi;
    public string Name => $"{_spec.Name}({Dimensions}D)";
    public bool IsMaximizing => false;

    public RealFunctionProblem(Benchmarks.Spec spec, int dimensions)
    {
        _spec = spec;
        Dimensions = dimensions;
    }

    public double Evaluate(double[] genome) => _spec.F(genome);

    public double[] CreateRandom(Rng rng) => RealOps.CreateRandom(Dimensions, Lo, Hi, rng);

    public double[] Clone(double[] genome) => RealOps.Copy(genome);

    /// <summary>The known global optimum, for measuring distance-to-optimum.</summary>
    public double[] OptimumPoint() => _spec.OptimumPoint(Dimensions);
}
