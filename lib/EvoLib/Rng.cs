namespace EvoLib;

/// <summary>
/// Seeded random source. Every experiment in this course must be reproducible,
/// so all stochastic operators take an <see cref="Rng"/> rather than touching
/// a global generator. Two runs with the same seed must produce identical output.
/// </summary>
public sealed class Rng
{
    private readonly Random _r;
    private double? _spareGaussian;

    public int Seed { get; }

    public Rng(int seed)
    {
        Seed = seed;
        _r = new Random(seed);
    }

    public double NextDouble() => _r.NextDouble();

    public double NextDouble(double lo, double hi) => lo + (hi - lo) * _r.NextDouble();

    /// <summary>Uniform integer in [0, exclusiveUpper).</summary>
    public int NextInt(int exclusiveUpper) => _r.Next(exclusiveUpper);

    /// <summary>Uniform integer in [lo, exclusiveHi).</summary>
    public int NextInt(int lo, int exclusiveHi) => _r.Next(lo, exclusiveHi);

    public bool NextBool() => _r.Next(2) == 0;

    /// <summary>True with probability <paramref name="p"/>.</summary>
    public bool Chance(double p) => _r.NextDouble() < p;

    /// <summary>
    /// Normally distributed sample via the polar (Marsaglia) method.
    /// Generates two deviates at a time and caches the spare.
    /// </summary>
    public double NextGaussian(double mean = 0.0, double stdDev = 1.0)
    {
        if (_spareGaussian is double spare)
        {
            _spareGaussian = null;
            return mean + stdDev * spare;
        }

        double u, v, sumSq;
        do
        {
            u = 2.0 * _r.NextDouble() - 1.0;
            v = 2.0 * _r.NextDouble() - 1.0;
            sumSq = u * u + v * v;
        }
        while (sumSq >= 1.0 || sumSq == 0.0);

        double f = Math.Sqrt(-2.0 * Math.Log(sumSq) / sumSq);
        _spareGaussian = v * f;
        return mean + stdDev * (u * f);
    }

    /// <summary>Cauchy deviate. Heavier tails than Gaussian; used by some ES variants.</summary>
    public double NextCauchy(double scale = 1.0)
        => scale * Math.Tan(Math.PI * (_r.NextDouble() - 0.5));

    /// <summary>In-place Fisher-Yates shuffle.</summary>
    public void Shuffle<T>(IList<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = _r.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    public T Pick<T>(IReadOnlyList<T> items) => items[_r.Next(items.Count)];

    /// <summary>
    /// <paramref name="k"/> distinct indices drawn from [0, n) without replacement.
    /// Uses partial Fisher-Yates, so cost is O(k) not O(n).
    /// </summary>
    public int[] SampleIndices(int n, int k)
    {
        if (k > n) throw new ArgumentException($"Cannot draw {k} distinct indices from {n}.", nameof(k));

        // Sparse swap map: only records positions actually touched.
        var swapped = new Dictionary<int, int>(k);
        var result = new int[k];

        for (int i = 0; i < k; i++)
        {
            int j = _r.Next(i, n);
            result[i] = swapped.TryGetValue(j, out int atJ) ? atJ : j;
            swapped[j] = swapped.TryGetValue(i, out int atI) ? atI : i;
        }
        return result;
    }

    /// <summary>Two distinct indices from [0, n). Convenience for picking parent pairs.</summary>
    public (int, int) NextPair(int n)
    {
        if (n < 2) throw new ArgumentException("Need at least 2 elements.", nameof(n));
        int a = _r.Next(n);
        int b = _r.Next(n - 1);
        if (b >= a) b++;
        return (a, b);
    }
}
