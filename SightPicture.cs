using System.Globalization;
using System.Text;
using EvoLib;

namespace AimbotJavalen;

/// <summary>Ground-truth pose of a signature in a generated scene.</summary>
public readonly record struct Pose(double X, double Y, double Scale, double RotationDegrees)
{
    public override string ToString()
        => $"x={X:F2} y={Y:F2} scale={Scale:F3} rot={RotationDegrees:F2}deg";

    /// <summary>Euclidean distance between two pose centres, in pixels.</summary>
    public double CentreDistance(Pose other)
    {
        double dx = X - other.X, dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

/// <summary>
/// A synthetic grayscale scene — <b>given</b>. Intensities are in [0,1].
/// </summary>
/// <remarks>
/// Entirely generated: a background falloff, some warm clutter blobs, one or more
/// abstract rectangular signatures with a hot core, and additive sensor noise.
/// There is no real imagery, sensor data, or geography anywhere in this project.
/// </remarks>
public sealed class Scene
{
    public double[,] Pixels { get; }
    public int Width { get; }
    public int Height { get; }

    /// <summary>Ground-truth pose of the intended signature.</summary>
    public Pose TruePose { get; }

    /// <summary>Poses of the decoy blobs, for false-positive scoring in Step 6.</summary>
    public IReadOnlyList<Pose> DecoyPoses { get; }

    public double SnrDb { get; }

    public Scene(double[,] pixels, Pose truePose, IReadOnlyList<Pose> decoyPoses, double snrDb)
    {
        Pixels = pixels;
        Height = pixels.GetLength(0);
        Width = pixels.GetLength(1);
        TruePose = truePose;
        DecoyPoses = decoyPoses;
        SnrDb = snrDb;
    }

    public double At(int row, int col)
        => row < 0 || row >= Height || col < 0 || col >= Width ? 0.0 : Pixels[row, col];

    /// <summary>Bilinear sample at fractional coordinates. Returns 0 outside the frame.</summary>
    public double Sample(double x, double y)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;

        double v00 = At(y0, x0), v10 = At(y0, x0 + 1);
        double v01 = At(y0 + 1, x0), v11 = At(y0 + 1, x0 + 1);

        return v00 * (1 - fx) * (1 - fy) + v10 * fx * (1 - fy)
             + v01 * (1 - fx) * fy       + v11 * fx * fy;
    }

    // ---- generation ------------------------------------------------------

    /// <summary>
    /// Builds a scene: background, clutter, decoys, one signature, then noise at
    /// the requested SNR.
    /// </summary>
    public static Scene Generate(
        int width, int height, Rng rng,
        double snrDb = 10.0, int clutterCount = 12, int decoyCount = 3)
    {
        var px = new double[height, width];

        // Background: a vertical falloff plus a slow horizontal ripple, so the
        // scene has non-uniform brightness. This is why detection must use NCC
        // (brightness-invariant) rather than raw SSD.
        for (int r = 0; r < height; r++)
        {
            for (int c = 0; c < width; c++)
            {
                double v = 0.15 + 0.25 * (r / (double)height);
                v += 0.03 * Math.Sin(6.0 * Math.PI * c / width);
                px[r, c] = v;
            }
        }

        // Generic clutter: soft warm blobs, clearly unlike a signature.
        for (int i = 0; i < clutterCount; i++)
        {
            double cx = rng.NextDouble(0, width);
            double cy = rng.NextDouble(0, height);
            double radius = rng.NextDouble(3, 12);
            double amp = rng.NextDouble(0.05, 0.25);
            AddBlob(px, cx, cy, radius, amp);
        }

        var signature = SignatureTemplate.Default;

        // Decoys: rectangles close in size and intensity to the real signature.
        // These are what make Step 6 hard -- they produce genuine secondary peaks
        // in the NCC surface, not merely noise.
        var decoys = new List<Pose>();
        for (int i = 0; i < decoyCount; i++)
        {
            var pose = new Pose(
                rng.NextDouble(0.15 * width, 0.85 * width),
                rng.NextDouble(0.15 * height, 0.85 * height),
                rng.NextDouble(0.7, 1.3),
                rng.NextDouble(0, 180));

            // Slightly dimmer than the real thing -- distinguishable in principle,
            // but not by peak NCC alone.
            AddSignature(px, signature, pose, intensityScale: rng.NextDouble(0.6, 0.85));
            decoys.Add(pose);
        }

        var truePose = new Pose(
            rng.NextDouble(0.2 * width, 0.8 * width),
            rng.NextDouble(0.2 * height, 0.8 * height),
            rng.NextDouble(0.8, 1.2),
            rng.NextDouble(0, 180));

        AddSignature(px, signature, truePose, intensityScale: 1.0);

        // Additive Gaussian noise at the requested SNR, measured against signal power.
        double signalPower = 0.0;
        for (int r = 0; r < height; r++)
            for (int c = 0; c < width; c++)
                signalPower += px[r, c] * px[r, c];
        signalPower /= width * height;

        double noiseSigma = Math.Sqrt(signalPower / Math.Pow(10.0, snrDb / 10.0));

        for (int r = 0; r < height; r++)
            for (int c = 0; c < width; c++)
                px[r, c] = Math.Clamp(px[r, c] + rng.NextGaussian(0, noiseSigma), 0.0, 1.0);

        return new Scene(px, truePose, decoys, snrDb);
    }

    private static void AddBlob(double[,] px, double cx, double cy, double radius, double amplitude)
    {
        int h = px.GetLength(0), w = px.GetLength(1);
        int r0 = Math.Max(0, (int)(cy - 3 * radius)), r1 = Math.Min(h - 1, (int)(cy + 3 * radius));
        int c0 = Math.Max(0, (int)(cx - 3 * radius)), c1 = Math.Min(w - 1, (int)(cx + 3 * radius));

        for (int r = r0; r <= r1; r++)
        {
            for (int c = c0; c <= c1; c++)
            {
                double dx = c - cx, dy = r - cy;
                px[r, c] += amplitude * Math.Exp(-(dx * dx + dy * dy) / (2 * radius * radius));
            }
        }
    }

    private static void AddSignature(double[,] px, SignatureTemplate t, Pose pose, double intensityScale)
    {
        int h = px.GetLength(0), w = px.GetLength(1);
        double halfW = 0.5 * t.Width * pose.Scale;
        double halfH = 0.5 * t.Height * pose.Scale;
        double reach = 2.0 * Math.Max(halfW, halfH);

        int r0 = Math.Max(0, (int)(pose.Y - reach)), r1 = Math.Min(h - 1, (int)(pose.Y + reach));
        int c0 = Math.Max(0, (int)(pose.X - reach)), c1 = Math.Min(w - 1, (int)(pose.X + reach));

        double theta = pose.RotationDegrees * Math.PI / 180.0;
        double cos = Math.Cos(-theta), sin = Math.Sin(-theta);

        for (int r = r0; r <= r1; r++)
        {
            for (int c = c0; c <= c1; c++)
            {
                double dx = c - pose.X, dy = r - pose.Y;
                double lx = dx * cos - dy * sin;
                double ly = dx * sin + dy * cos;
                px[r, c] += intensityScale * t.Intensity(lx / pose.Scale, ly / pose.Scale);
            }
        }
    }

    // ---- I/O -------------------------------------------------------------

    /// <summary>Writes PGM (P2, ASCII). Opens in any image viewer, needs no library.</summary>
    public void SavePgm(string path)
    {
        var sb = new StringBuilder();
        sb.Append("P2\n").Append(Width).Append(' ').Append(Height).Append("\n255\n");

        for (int r = 0; r < Height; r++)
        {
            for (int c = 0; c < Width; c++)
            {
                sb.Append((int)Math.Round(Math.Clamp(Pixels[r, c], 0, 1) * 255));
                sb.Append(c == Width - 1 ? '\n' : ' ');
            }
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString());
    }

    /// <summary>Writes ground truth beside the image, for automated scoring.</summary>
    public void SaveTruth(string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"snr_db {SnrDb.ToString("R", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"target {F(TruePose.X)} {F(TruePose.Y)} {F(TruePose.Scale)} {F(TruePose.RotationDegrees)}");
        foreach (var d in DecoyPoses)
            sb.AppendLine($"decoy {F(d.X)} {F(d.Y)} {F(d.Scale)} {F(d.RotationDegrees)}");

        File.WriteAllText(path, sb.ToString());
        static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    }

    public static Scene LoadPgm(string path, string? truthPath = null)
    {
        var tokens = File.ReadAllText(path)
                         .Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens[0] != "P2") throw new InvalidDataException("Only ASCII PGM (P2) is supported.");

        int w = int.Parse(tokens[1], CultureInfo.InvariantCulture);
        int h = int.Parse(tokens[2], CultureInfo.InvariantCulture);
        double max = double.Parse(tokens[3], CultureInfo.InvariantCulture);

        var px = new double[h, w];
        for (int i = 0; i < w * h; i++)
            px[i / w, i % w] = double.Parse(tokens[4 + i], CultureInfo.InvariantCulture) / max;

        var truePose = default(Pose);
        var decoys = new List<Pose>();
        double snr = double.NaN;

        truthPath ??= Path.ChangeExtension(path, ".truth");
        if (File.Exists(truthPath))
        {
            foreach (var line in File.ReadLines(truthPath))
            {
                var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (f.Length == 0) continue;

                if (f[0] == "snr_db") { snr = double.Parse(f[1], CultureInfo.InvariantCulture); continue; }
                if (f.Length < 5) continue;

                var pose = new Pose(
                    double.Parse(f[1], CultureInfo.InvariantCulture),
                    double.Parse(f[2], CultureInfo.InvariantCulture),
                    double.Parse(f[3], CultureInfo.InvariantCulture),
                    double.Parse(f[4], CultureInfo.InvariantCulture));

                if (f[0] == "target") truePose = pose; else decoys.Add(pose);
            }
        }

        return new Scene(px, truePose, decoys, snr);
    }
}

/// <summary>
/// The abstract signature template — <b>given</b>. A rectangle with a hot core and
/// a soft edge falloff, defined analytically so it can be sampled at any scale and
/// rotation without resampling artefacts.
/// </summary>
public sealed class SignatureTemplate
{
    public double Width { get; }
    public double Height { get; }
    public double EdgeSoftness { get; }
    public double CoreIntensity { get; }

    public SignatureTemplate(double width, double height, double edgeSoftness, double coreIntensity)
    {
        Width = width;
        Height = height;
        EdgeSoftness = edgeSoftness;
        CoreIntensity = coreIntensity;
    }

    /// <summary>A 24x10 rectangle: a plausible aspect ratio for a vehicle-like signature.</summary>
    public static readonly SignatureTemplate Default = new(24.0, 10.0, 2.0, 0.55);

    /// <summary>
    /// Intensity at template-local coordinates (origin at centre, unrotated,
    /// unscaled). Smooth everywhere, which keeps the NCC surface differentiable-ish
    /// and avoids the jagged local optima that a hard-edged template creates.
    /// </summary>
    public double Intensity(double lx, double ly)
    {
        double ex = Falloff(Math.Abs(lx), 0.5 * Width);
        double ey = Falloff(Math.Abs(ly), 0.5 * Height);
        return CoreIntensity * ex * ey;

        double Falloff(double d, double half)
            => d <= half ? 1.0 : Math.Exp(-(d - half) * (d - half) / (2 * EdgeSoftness * EdgeSoftness));
    }

    /// <summary>Half-diagonal, so a caller can size the sampling window.</summary>
    public double Reach => 0.5 * Math.Sqrt(Width * Width + Height * Height) + 3 * EdgeSoftness;
}
