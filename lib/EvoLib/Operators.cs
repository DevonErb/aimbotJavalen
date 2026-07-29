namespace EvoLib;

/// <summary>
/// Variation operators for bitstring genomes.
/// </summary>
/// <remarks>
/// These are provided so Projects 1-2 have something working to build on. From
/// Project 3 onward you will be asked to write operators yourself; read these as
/// worked examples of the expected shape (pure functions of parents + Rng, never
/// mutating a parent in place).
/// </remarks>
public static class BitstringOps
{
    public static bool[] CreateRandom(int length, Rng rng)
    {
        var g = new bool[length];
        for (int i = 0; i < length; i++) g[i] = rng.NextBool();
        return g;
    }

    /// <summary>Single-point crossover. Cut point is in [1, length-1] so both parents contribute.</summary>
    public static (bool[] c1, bool[] c2) OnePointCrossover(bool[] p1, bool[] p2, Rng rng)
    {
        int n = p1.Length;
        var c1 = new bool[n];
        var c2 = new bool[n];
        int cut = rng.NextInt(1, n);

        for (int i = 0; i < n; i++)
        {
            c1[i] = i < cut ? p1[i] : p2[i];
            c2[i] = i < cut ? p2[i] : p1[i];
        }
        return (c1, c2);
    }

    /// <summary>Uniform crossover: each gene independently inherited from either parent.</summary>
    public static (bool[] c1, bool[] c2) UniformCrossover(bool[] p1, bool[] p2, Rng rng, double swapProbability = 0.5)
    {
        int n = p1.Length;
        var c1 = new bool[n];
        var c2 = new bool[n];

        for (int i = 0; i < n; i++)
        {
            bool swap = rng.Chance(swapProbability);
            c1[i] = swap ? p2[i] : p1[i];
            c2[i] = swap ? p1[i] : p2[i];
        }
        return (c1, c2);
    }

    /// <summary>
    /// Bit-flip mutation, applied per gene. The standard default rate is 1/L,
    /// which flips one bit per genome in expectation.
    /// </summary>
    public static void FlipMutate(bool[] genome, double perGeneRate, Rng rng)
    {
        for (int i = 0; i < genome.Length; i++)
            if (rng.Chance(perGeneRate)) genome[i] = !genome[i];
    }

    public static bool[] Copy(bool[] genome) => (bool[])genome.Clone();

    public static string ToBitString(bool[] genome)
        => string.Create(genome.Length, genome, (span, g) =>
        {
            for (int i = 0; i < g.Length; i++) span[i] = g[i] ? '1' : '0';
        });

    public static int CountOnes(bool[] genome)
    {
        int c = 0;
        foreach (var b in genome) if (b) c++;
        return c;
    }

    public static int HammingDistance(bool[] a, bool[] b)
    {
        int d = 0;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) d++;
        return d;
    }
}

/// <summary>Variation operators for real-valued (floating point) genomes.</summary>
public static class RealOps
{
    public static double[] CreateRandom(int dimensions, double lo, double hi, Rng rng)
    {
        var g = new double[dimensions];
        for (int i = 0; i < dimensions; i++) g[i] = rng.NextDouble(lo, hi);
        return g;
    }

    /// <summary>Whole-arithmetic crossover: children are weighted averages of the parents.</summary>
    public static (double[] c1, double[] c2) ArithmeticCrossover(double[] p1, double[] p2, Rng rng)
    {
        double alpha = rng.NextDouble();
        int n = p1.Length;
        var c1 = new double[n];
        var c2 = new double[n];

        for (int i = 0; i < n; i++)
        {
            c1[i] = alpha * p1[i] + (1 - alpha) * p2[i];
            c2[i] = (1 - alpha) * p1[i] + alpha * p2[i];
        }
        return (c1, c2);
    }

    /// <summary>
    /// Gaussian ("creep") mutation with reflection at the box bounds. Reflecting
    /// rather than clamping avoids piling probability mass onto the boundary.
    /// </summary>
    public static void GaussianMutate(double[] genome, double sigma, double lo, double hi, Rng rng, double perGeneRate = 1.0)
    {
        for (int i = 0; i < genome.Length; i++)
        {
            if (!rng.Chance(perGeneRate)) continue;
            genome[i] = Reflect(genome[i] + rng.NextGaussian(0.0, sigma), lo, hi);
        }
    }

    /// <summary>Folds a value back into [lo, hi] by repeated reflection at the bounds.</summary>
    public static double Reflect(double x, double lo, double hi)
    {
        if (hi <= lo) return lo;
        double span = hi - lo;

        while (x < lo || x > hi)
        {
            if (x < lo) x = lo + (lo - x);
            if (x > hi) x = hi - (x - hi);

            // Guard against pathological sigma sending x far outside the box.
            if (double.IsNaN(x) || double.IsInfinity(x)) return lo + 0.5 * span;
        }
        return x;
    }

    public static double[] Copy(double[] genome) => (double[])genome.Clone();

    public static double EuclideanDistance(double[] a, double[] b)
    {
        double s = 0.0;
        for (int i = 0; i < a.Length; i++) { double d = a[i] - b[i]; s += d * d; }
        return Math.Sqrt(s);
    }
}

/// <summary>Variation operators for permutation genomes (Project 6 onward).</summary>
public static class PermutationOps
{
    /// <summary>A uniformly random permutation of 0..n-1.</summary>
    public static int[] CreateRandom(int n, Rng rng)
    {
        var p = Enumerable.Range(0, n).ToArray();
        rng.Shuffle(p);
        return p;
    }

    /// <summary>Swap two randomly chosen positions.</summary>
    public static void SwapMutate(int[] genome, Rng rng)
    {
        var (i, j) = rng.NextPair(genome.Length);
        (genome[i], genome[j]) = (genome[j], genome[i]);
    }

    /// <summary>
    /// Reverse a random contiguous segment (2-opt move). For TSP this is far
    /// stronger than swap: it changes exactly two edges rather than up to four.
    /// </summary>
    public static void InversionMutate(int[] genome, Rng rng)
    {
        var (a, b) = rng.NextPair(genome.Length);
        int i = Math.Min(a, b), j = Math.Max(a, b);
        while (i < j)
        {
            (genome[i], genome[j]) = (genome[j], genome[i]);
            i++;
            j--;
        }
    }

    public static int[] Copy(int[] genome) => (int[])genome.Clone();

    /// <summary>Throws if the genome is not a valid permutation of 0..n-1. Use in unit tests.</summary>
    public static void Validate(int[] genome)
    {
        var seen = new bool[genome.Length];
        foreach (var v in genome)
        {
            if (v < 0 || v >= genome.Length) throw new InvalidOperationException($"Value {v} out of range.");
            if (seen[v]) throw new InvalidOperationException($"Value {v} appears more than once.");
            seen[v] = true;
        }
    }
}
