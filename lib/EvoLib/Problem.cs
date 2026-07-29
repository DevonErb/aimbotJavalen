namespace EvoLib;

/// <summary>
/// An optimization problem over genomes of type <typeparamref name="TGenome"/>.
/// </summary>
/// <remarks>
/// Note the deliberate split: a problem knows how to *make* and *score* a genome,
/// but knows nothing about selection, crossover, or mutation. Those are the
/// algorithm's business. Keeping that boundary clean is what lets you run the
/// same GA against Project 2's OneMax and Project 6's TSP without rewriting it.
/// </remarks>
public interface IProblem<TGenome>
{
    string Name { get; }

    /// <summary>
    /// True if higher fitness is better. Every selection operator in this library
    /// assumes maximization, so minimization problems must either negate their
    /// objective or be wrapped (see <see cref="Minimized{T}"/>).
    /// </summary>
    bool IsMaximizing { get; }

    double Evaluate(TGenome genome);

    TGenome CreateRandom(Rng rng);

    /// <summary>Deep copy. Genomes are mutated in place, so this must not alias.</summary>
    TGenome Clone(TGenome genome);
}

/// <summary>
/// Wraps a minimization problem so it presents as maximization (fitness = -objective).
/// The raw objective is still reachable via <see cref="Objective"/> for reporting.
/// </summary>
public sealed class Minimized<TGenome> : IProblem<TGenome>
{
    private readonly IProblem<TGenome> _inner;

    public Minimized(IProblem<TGenome> inner)
    {
        if (inner.IsMaximizing)
            throw new ArgumentException("Minimized<T> expects a minimization problem.", nameof(inner));
        _inner = inner;
    }

    public string Name => _inner.Name;
    public bool IsMaximizing => true;
    public double Evaluate(TGenome genome) => -_inner.Evaluate(genome);
    public double Objective(TGenome genome) => _inner.Evaluate(genome);
    public TGenome CreateRandom(Rng rng) => _inner.CreateRandom(rng);
    public TGenome Clone(TGenome genome) => _inner.Clone(genome);
}

/// <summary>
/// Decorator that counts fitness evaluations. Wall-clock time is a bad way to
/// compare evolutionary algorithms — machines differ, and most of the cost is in
/// <c>Evaluate</c> anyway. Comparisons in this course are made at equal evaluation
/// budget, so wrap your problem in this and report the counter.
/// </summary>
public sealed class CountingProblem<TGenome> : IProblem<TGenome>
{
    private readonly IProblem<TGenome> _inner;

    public long Evaluations { get; private set; }

    public CountingProblem(IProblem<TGenome> inner) => _inner = inner;

    public string Name => _inner.Name;
    public bool IsMaximizing => _inner.IsMaximizing;
    public TGenome CreateRandom(Rng rng) => _inner.CreateRandom(rng);
    public TGenome Clone(TGenome genome) => _inner.Clone(genome);

    public double Evaluate(TGenome genome)
    {
        Evaluations++;
        return _inner.Evaluate(genome);
    }

    public void Reset() => Evaluations = 0;
}

/// <summary>A genome paired with its cached fitness.</summary>
public sealed class Individual<TGenome>
{
    public TGenome Genome { get; set; }

    /// <summary>NaN until evaluated. Invalidate by assigning NaN after mutating the genome.</summary>
    public double Fitness { get; set; } = double.NaN;

    public bool IsEvaluated => !double.IsNaN(Fitness);

    public Individual(TGenome genome) => Genome = genome;

    public Individual(TGenome genome, double fitness)
    {
        Genome = genome;
        Fitness = fitness;
    }

    /// <summary>Evaluate if not already cached. Returns fitness either way.</summary>
    public double EnsureEvaluated(IProblem<TGenome> problem)
    {
        if (!IsEvaluated) Fitness = problem.Evaluate(Genome);
        return Fitness;
    }

    public Individual<TGenome> Copy(IProblem<TGenome> problem)
        => new(problem.Clone(Genome), Fitness);

    public override string ToString() => $"fitness={Fitness:F6}";
}

/// <summary>Helpers for whole populations.</summary>
public static class PopulationOps
{
    public static Individual<T>[] CreateRandom<T>(IProblem<T> problem, int size, Rng rng)
    {
        var pop = new Individual<T>[size];
        for (int i = 0; i < size; i++) pop[i] = new Individual<T>(problem.CreateRandom(rng));
        return pop;
    }

    /// <summary>Evaluates every unevaluated member. Returns the number of new evaluations.</summary>
    public static int EvaluateAll<T>(Individual<T>[] population, IProblem<T> problem)
    {
        int n = 0;
        foreach (var ind in population)
        {
            if (!ind.IsEvaluated) { ind.Fitness = problem.Evaluate(ind.Genome); n++; }
        }
        return n;
    }

    public static double[] Fitnesses<T>(this IReadOnlyList<Individual<T>> population)
    {
        var f = new double[population.Count];
        for (int i = 0; i < population.Count; i++) f[i] = population[i].Fitness;
        return f;
    }

    /// <summary>Highest-fitness member. Assumes maximization.</summary>
    public static Individual<T> Best<T>(this IReadOnlyList<Individual<T>> population)
    {
        var best = population[0];
        for (int i = 1; i < population.Count; i++)
            if (population[i].Fitness > best.Fitness) best = population[i];
        return best;
    }

    /// <summary>Indices of the <paramref name="count"/> fittest members, best first.</summary>
    public static int[] TopIndices<T>(this IReadOnlyList<Individual<T>> population, int count)
        => Enumerable.Range(0, population.Count)
                     .OrderByDescending(i => population[i].Fitness)
                     .Take(count)
                     .ToArray();
}
