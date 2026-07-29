using System.Globalization;
using System.Text;

namespace EvoLib;

/// <summary>Summary of one generation. Immutable so a RunLog is a clean audit trail.</summary>
public readonly record struct GenerationStats(
    int Generation,
    double Best,
    double Mean,
    double Worst,
    double StdDev,
    double Diversity,
    long Evaluations)
{
    public static GenerationStats From(
        int generation, IReadOnlyList<double> fitnesses, double diversity, long evaluations)
    {
        int n = fitnesses.Count;
        double best = double.NegativeInfinity, worst = double.PositiveInfinity, sum = 0.0;

        for (int i = 0; i < n; i++)
        {
            double f = fitnesses[i];
            if (f > best) best = f;
            if (f < worst) worst = f;
            sum += f;
        }

        double mean = sum / n;
        double sumSq = 0.0;
        for (int i = 0; i < n; i++)
        {
            double d = fitnesses[i] - mean;
            sumSq += d * d;
        }

        return new GenerationStats(
            generation, best, mean, worst, Math.Sqrt(sumSq / n), diversity, evaluations);
    }
}

/// <summary>
/// Per-generation record of a single run, plus CSV export.
/// </summary>
/// <remarks>
/// Every project in this course asks for convergence plots. Produce them from the
/// CSV this class writes rather than from numbers copied out of the console —
/// it keeps your figures reproducible and your grader able to check them.
/// </remarks>
public sealed class RunLog
{
    private readonly List<GenerationStats> _history = new();

    /// <summary>Series name used to group rows in the CSV. Settable so a driver
    /// can label a log after the fact without threading the name through.</summary>
    public string Label { get; set; }

    public int Seed { get; }
    public IReadOnlyList<GenerationStats> History => _history;

    public RunLog(string label, int seed)
    {
        Label = label;
        Seed = seed;
    }

    public void Record(GenerationStats stats) => _history.Add(stats);

    public void Record(int generation, IReadOnlyList<double> fitnesses, double diversity = double.NaN, long evaluations = 0)
        => _history.Add(GenerationStats.From(generation, fitnesses, diversity, evaluations));

    public GenerationStats Final => _history[^1];

    public double BestEver => _history.Max(h => h.Best);

    /// <summary>
    /// First generation at which Best reached <paramref name="target"/>, or -1 if never.
    /// This is the "time to target" statistic used for success-rate tables.
    /// </summary>
    public int GenerationReaching(double target)
    {
        for (int i = 0; i < _history.Count; i++)
            if (_history[i].Best >= target) return _history[i].Generation;
        return -1;
    }

    public void WriteCsv(string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine("label,seed,generation,best,mean,worst,stddev,diversity,evaluations");

        foreach (var h in _history)
        {
            sb.Append(Label).Append(',')
              .Append(Seed).Append(',')
              .Append(h.Generation).Append(',')
              .Append(h.Best.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(h.Mean.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(h.Worst.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(h.StdDev.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(h.Diversity.ToString("R", CultureInfo.InvariantCulture)).Append(',')
              .Append(h.Evaluations)
              .AppendLine();
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString());
    }

    /// <summary>Appends many runs into one tidy CSV suitable for grouping in pandas/R.</summary>
    public static void WriteCsv(string path, IEnumerable<RunLog> runs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("label,seed,generation,best,mean,worst,stddev,diversity,evaluations");

        foreach (var run in runs)
        {
            foreach (var h in run.History)
            {
                sb.Append(run.Label).Append(',')
                  .Append(run.Seed).Append(',')
                  .Append(h.Generation).Append(',')
                  .Append(h.Best.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(h.Mean.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(h.Worst.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(h.StdDev.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(h.Diversity.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(h.Evaluations)
                  .AppendLine();
            }
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString());
    }

    public void PrintProgress(int everyNGenerations = 10)
    {
        foreach (var h in _history)
        {
            if (h.Generation % everyNGenerations != 0 && h.Generation != _history[^1].Generation) continue;
            Console.WriteLine(
                $"  gen {h.Generation,5}  best {h.Best,12:F6}  mean {h.Mean,12:F6}  sd {h.StdDev,10:F6}  div {h.Diversity,8:F4}");
        }
    }
}

/// <summary>Descriptive statistics over independent runs.</summary>
public static class Summary
{
    public static double Mean(IReadOnlyList<double> xs)
    {
        double s = 0.0;
        foreach (var x in xs) s += x;
        return s / xs.Count;
    }

    /// <summary>Sample standard deviation (n-1 denominator).</summary>
    public static double StdDev(IReadOnlyList<double> xs)
    {
        if (xs.Count < 2) return 0.0;
        double m = Mean(xs), sumSq = 0.0;
        foreach (var x in xs) { double d = x - m; sumSq += d * d; }
        return Math.Sqrt(sumSq / (xs.Count - 1));
    }

    public static double Median(IReadOnlyList<double> xs)
    {
        var sorted = xs.OrderBy(x => x).ToArray();
        int n = sorted.Length;
        return n % 2 == 1 ? sorted[n / 2] : 0.5 * (sorted[n / 2 - 1] + sorted[n / 2]);
    }

    public static (double lo, double hi) MinMax(IReadOnlyList<double> xs)
        => (xs.Min(), xs.Max());

    /// <summary>
    /// Formats a "mean +/- sd (median) [min, max]" cell for results tables.
    /// Report this, not a single lucky run.
    /// </summary>
    public static string Describe(IReadOnlyList<double> xs, int decimals = 4)
    {
        string f = "F" + decimals;
        var (lo, hi) = MinMax(xs);
        return $"{Mean(xs).ToString(f)} +/- {StdDev(xs).ToString(f)} " +
               $"(med {Median(xs).ToString(f)}) [{lo.ToString(f)}, {hi.ToString(f)}]";
    }
}

/// <summary>Population diversity measures. Which one applies depends on the encoding.</summary>
public static class Diversity
{
    /// <summary>
    /// Mean pairwise Hamming distance, normalized to [0,1] by genome length.
    /// 0 means the population has fully converged to one genotype.
    /// </summary>
    public static double Hamming(IReadOnlyList<bool[]> genomes)
    {
        int n = genomes.Count;
        if (n < 2) return 0.0;

        int length = genomes[0].Length;
        long total = 0;
        long pairs = 0;

        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                int d = 0;
                for (int b = 0; b < length; b++) if (genomes[i][b] != genomes[j][b]) d++;
                total += d;
                pairs++;
            }
        }
        return (double)total / pairs / length;
    }

    /// <summary>
    /// Mean per-gene standard deviation for real-valued genomes. A cheap O(n*d)
    /// stand-in for pairwise Euclidean distance, which is O(n^2*d).
    /// </summary>
    public static double MeanGeneStdDev(IReadOnlyList<double[]> genomes)
    {
        int n = genomes.Count;
        if (n < 2) return 0.0;
        int d = genomes[0].Length;

        double acc = 0.0;
        for (int g = 0; g < d; g++)
        {
            double mean = 0.0;
            for (int i = 0; i < n; i++) mean += genomes[i][g];
            mean /= n;

            double sumSq = 0.0;
            for (int i = 0; i < n; i++) { double diff = genomes[i][g] - mean; sumSq += diff * diff; }
            acc += Math.Sqrt(sumSq / n);
        }
        return acc / d;
    }

    /// <summary>Fraction of genotypically distinct individuals, in [0,1].</summary>
    public static double UniqueFraction<T>(IReadOnlyList<T[]> genomes) where T : notnull
    {
        var seen = new HashSet<string>();
        foreach (var g in genomes) seen.Add(string.Join(",", g));
        return (double)seen.Count / genomes.Count;
    }
}
