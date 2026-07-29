using System.Globalization;

namespace EvoLib;

/// <summary>
/// Minimal <c>--key value</c> command-line parser, shared by every project driver.
/// </summary>
/// <remarks>
/// Deliberately tiny — parsing arguments is not what this course is about, and a
/// dependency on a real CLI package would be one more thing to install. Bare
/// <c>--flag</c> with no following value is treated as <c>true</c>.
/// </remarks>
public sealed class Args
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _read = new(StringComparer.OrdinalIgnoreCase);

    public Args(IEnumerable<string> argv)
    {
        var list = argv.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            string a = list[i];
            if (!a.StartsWith("--", StringComparison.Ordinal)) continue;

            string key = a[2..];
            bool hasValue = i + 1 < list.Count && !list[i + 1].StartsWith("--", StringComparison.Ordinal);
            _values[key] = hasValue ? list[++i] : "true";
        }
    }

    public bool Has(string key) => _values.ContainsKey(key);

    public string Get(string key, string fallback)
    {
        _read.Add(key);
        return _values.TryGetValue(key, out var v) ? v : fallback;
    }

    public int GetInt(string key, int fallback)
    {
        _read.Add(key);
        if (!_values.TryGetValue(key, out var v)) return fallback;
        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            throw new ArgumentException($"--{key} expects an integer, got '{v}'.");
        return parsed;
    }

    public double GetDouble(string key, double fallback)
    {
        _read.Add(key);
        if (!_values.TryGetValue(key, out var v)) return fallback;
        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            throw new ArgumentException($"--{key} expects a number, got '{v}'.");
        return parsed;
    }

    public bool GetBool(string key, bool fallback)
    {
        _read.Add(key);
        if (!_values.TryGetValue(key, out var v)) return fallback;
        return v.Equals("true", StringComparison.OrdinalIgnoreCase)
            || v.Equals("1", StringComparison.Ordinal)
            || v.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Flags supplied but never queried — almost always a typo such as
    /// <c>--seed</c> for <c>--seeds</c>, which would otherwise silently use the
    /// default and quietly invalidate a whole experiment.
    /// </summary>
    public IEnumerable<string> UnrecognizedKeys() => _values.Keys.Where(k => !_read.Contains(k));

    public void WarnAboutUnrecognized()
    {
        foreach (var key in UnrecognizedKeys())
            Console.Error.WriteLine($"warning: unrecognized flag --{key} (ignored)");
    }
}
