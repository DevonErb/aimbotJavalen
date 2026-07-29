namespace EvoLib;

/// <summary>
/// A parent selection operator.
/// </summary>
/// <remarks>
/// Selection needs nothing but fitness values, so this interface takes a fitness
/// vector and returns *indices*. That keeps every operator here usable regardless
/// of whether your genome is a bitstring, a permutation, or an expression tree.
/// All implementations assume maximization.
/// </remarks>
public interface ISelection
{
    string Name { get; }

    /// <summary>
    /// Choose <paramref name="count"/> parent indices from a population described
    /// by <paramref name="fitnesses"/>. Selection is with replacement: the same
    /// index may legitimately be returned more than once.
    /// </summary>
    int[] Select(IReadOnlyList<double> fitnesses, int count, Rng rng);
}

/// <summary>
/// k-tournament selection. Draw k members uniformly at random, return the fittest.
/// Selection pressure rises with k; k=1 is random selection, k=population size is
/// deterministic "always pick the best".
/// </summary>
public sealed class TournamentSelection : ISelection
{
    public int TournamentSize { get; }

    public string Name => $"Tournament(k={TournamentSize})";

    public TournamentSelection(int tournamentSize = 2)
    {
        if (tournamentSize < 1) throw new ArgumentOutOfRangeException(nameof(tournamentSize));
        TournamentSize = tournamentSize;
    }

    public int[] Select(IReadOnlyList<double> fitnesses, int count, Rng rng)
    {
        int n = fitnesses.Count;
        int k = Math.Min(TournamentSize, n);
        var chosen = new int[count];

        for (int i = 0; i < count; i++)
        {
            int best = rng.NextInt(n);
            for (int t = 1; t < k; t++)
            {
                int challenger = rng.NextInt(n);
                if (fitnesses[challenger] > fitnesses[best]) best = challenger;
            }
            chosen[i] = best;
        }
        return chosen;
    }
}

/// <summary>
/// Fitness-proportionate ("roulette wheel") selection: P(i) proportional to f(i).
/// </summary>
/// <remarks>
/// Two well-known failure modes you will measure in Project 3:
/// <list type="bullet">
///   <item>Premature convergence — one early superindividual dominates the wheel.</item>
///   <item>Loss of pressure — once fitnesses bunch up, every slice is nearly equal
///         and selection degenerates toward random.</item>
/// </list>
/// It also breaks outright on negative fitness. This implementation shifts the
/// whole vector to be non-negative first, which is the usual patch, but note that
/// the shift itself changes the selection probabilities.
/// </remarks>
public sealed class RouletteWheelSelection : ISelection
{
    public string Name => "RouletteWheel";

    public int[] Select(IReadOnlyList<double> fitnesses, int count, Rng rng)
    {
        int n = fitnesses.Count;

        double min = fitnesses[0];
        for (int i = 1; i < n; i++) if (fitnesses[i] < min) min = fitnesses[i];
        double shift = min < 0 ? -min : 0.0;

        var cumulative = new double[n];
        double total = 0.0;
        for (int i = 0; i < n; i++)
        {
            total += fitnesses[i] + shift;
            cumulative[i] = total;
        }

        var chosen = new int[count];

        // Degenerate case: every member identical (total == 0) -> uniform.
        if (total <= 0.0)
        {
            for (int i = 0; i < count; i++) chosen[i] = rng.NextInt(n);
            return chosen;
        }

        for (int i = 0; i < count; i++)
        {
            double target = rng.NextDouble() * total;
            int lo = 0, hi = n - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (cumulative[mid] < target) lo = mid + 1; else hi = mid;
            }
            chosen[i] = lo;
        }
        return chosen;
    }
}

/// <summary>Uniform random selection. The k=1 baseline: no selection pressure at all.</summary>
public sealed class RandomSelection : ISelection
{
    public string Name => "Random";

    public int[] Select(IReadOnlyList<double> fitnesses, int count, Rng rng)
    {
        var chosen = new int[count];
        for (int i = 0; i < count; i++) chosen[i] = rng.NextInt(fitnesses.Count);
        return chosen;
    }
}

/// <summary>Survivor-selection helpers.</summary>
public static class Survivor
{
    /// <summary>
    /// Generational replacement with elitism: the <paramref name="eliteCount"/> fittest
    /// parents are carried over unchanged, the rest of the next generation comes from
    /// <paramref name="offspring"/>.
    /// </summary>
    public static Individual<T>[] Elitist<T>(
        Individual<T>[] parents,
        Individual<T>[] offspring,
        int eliteCount,
        IProblem<T> problem)
    {
        if (eliteCount <= 0) return offspring;

        int popSize = parents.Length;
        var elites = parents.TopIndices(Math.Min(eliteCount, popSize));
        var next = new Individual<T>[popSize];

        for (int i = 0; i < elites.Length; i++)
            next[i] = parents[elites[i]].Copy(problem);

        // Fill the remainder with the best offspring available.
        var ranked = offspring.TopIndices(Math.Min(popSize - elites.Length, offspring.Length));
        for (int i = 0; i < ranked.Length; i++)
            next[elites.Length + i] = offspring[ranked[i]];

        // If offspring were too few, pad with more parents.
        for (int i = elites.Length + ranked.Length; i < popSize; i++)
            next[i] = parents[i % popSize].Copy(problem);

        return next;
    }

    /// <summary>(mu + lambda): parents and offspring compete together for survival.</summary>
    public static Individual<T>[] MuPlusLambda<T>(
        Individual<T>[] parents, Individual<T>[] offspring, int mu)
    {
        return parents.Concat(offspring)
                      .OrderByDescending(ind => ind.Fitness)
                      .Take(mu)
                      .ToArray();
    }

    /// <summary>(mu , lambda): parents are discarded; only offspring may survive.</summary>
    public static Individual<T>[] MuCommaLambda<T>(Individual<T>[] offspring, int mu)
    {
        if (offspring.Length < mu)
            throw new ArgumentException($"(mu,lambda) requires lambda >= mu; got lambda={offspring.Length}, mu={mu}.");

        return offspring.OrderByDescending(ind => ind.Fitness).Take(mu).ToArray();
    }
}
