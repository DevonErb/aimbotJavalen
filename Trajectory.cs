using EvoLib;

namespace AimbotJavalen;

/// <summary>
/// Pinhole camera over a flat ground plane — <b>given</b>. Converts an image row
/// to a ground range, so a detected pose becomes a planning coordinate.
/// </summary>
/// <remarks>
/// Deliberately simple: no lens distortion, no terrain, no georeferencing. The
/// only property that matters pedagogically is that <b>range error grows sharply
/// with distance</b> — near the horizon a one-pixel error maps to an enormous
/// ground error. That non-linearity is most of the detection contribution to the
/// Step 11 error budget, and you should show it rather than assert it.
/// </remarks>
public sealed class Camera
{
    public double HeightMetres { get; }
    public double PitchDegrees { get; }
    public double VerticalFovDegrees { get; }
    public int ImageHeight { get; }
    public int ImageWidth { get; }

    public Camera(double heightMetres, double pitchDegrees, double verticalFovDegrees, int imageWidth, int imageHeight)
    {
        HeightMetres = heightMetres;
        PitchDegrees = pitchDegrees;
        VerticalFovDegrees = verticalFovDegrees;
        ImageWidth = imageWidth;
        ImageHeight = imageHeight;
    }

    public static Camera Default(int width, int height) => new(2.0, -3.0, 20.0, width, height);

    /// <summary>
    /// Ground range for an image row. Rows above the horizon return
    /// <see cref="double.PositiveInfinity"/>.
    /// </summary>
    public double GroundRange(double row)
    {
        // Depression angle below horizontal for this row (row 0 is the top).
        double centreOffset = (row - ImageHeight / 2.0) / (ImageHeight / 2.0);
        double angle = PitchDegrees - centreOffset * (VerticalFovDegrees / 2.0);
        double rad = angle * Math.PI / 180.0;

        // Looking level or up: the ray never meets the ground plane.
        if (rad >= -1e-6) return double.PositiveInfinity;

        return HeightMetres / Math.Tan(-rad);
    }

    /// <summary>Lateral offset in metres for an image column at the given range.</summary>
    public double LateralOffset(double col, double range)
    {
        double horizontalFov = VerticalFovDegrees * ImageWidth / ImageHeight;
        double centreOffset = (col - ImageWidth / 2.0) / (ImageWidth / 2.0);
        return range * Math.Tan(centreOffset * (horizontalFov / 2.0) * Math.PI / 180.0);
    }

    /// <summary>Ground position (down-range, cross-range) in metres for a detected pose.</summary>
    public (double Range, double Lateral) ToGround(Pose pose)
    {
        double range = GroundRange(pose.Y);
        return (range, double.IsInfinity(range) ? double.NaN : LateralOffset(pose.X, range));
    }

    /// <summary>
    /// Ground range error produced by a one-pixel row error. Use this to build the
    /// sensitivity curve for the Step 11 error budget.
    /// </summary>
    public double RangeSensitivity(double row)
    {
        double a = GroundRange(row);
        double b = GroundRange(row + 1);
        return double.IsInfinity(a) || double.IsInfinity(b) ? double.PositiveInfinity : Math.Abs(b - a);
    }
}

/// <summary>Flight profile constraints, and which the caller wants enforced.</summary>
public sealed record FlightConstraints
{
    /// <summary>Minimum clearance above the obstacle profile, in metres.</summary>
    public double MinClearance { get; init; } = 5.0;

    /// <summary>Minimum acceptable terminal impact angle, degrees below horizontal.</summary>
    public double MinTerminalAngle { get; init; } = 60.0;

    /// <summary>Maximum acceptable terminal impact angle.</summary>
    public double MaxTerminalAngle { get; init; } = 90.0;

    public double MaxFlightTime { get; init; } = 30.0;

    /// <summary>Bound on total commanded manoeuvre effort (integrated |turn rate|).</summary>
    public double MaxManoeuvreEffort { get; init; } = 500.0;

    /// <summary>Obstacle height in metres at a given down-range distance.</summary>
    public Func<double, double> ObstacleProfile { get; init; } = _ => 0.0;

    /// <summary>A ridge midway to the target: the constraint that makes direct profiles fail.</summary>
    public static Func<double, double> Ridge(double peakRange, double peakHeight, double width)
        => r => peakHeight * Math.Exp(-(r - peakRange) * (r - peakRange) / (2 * width * width));

    public static FlightConstraints Direct => new() { MinTerminalAngle = 0.0, MaxTerminalAngle = 30.0 };
    public static FlightConstraints TopAttack => new() { MinTerminalAngle = 60.0, MaxTerminalAngle = 90.0 };
}

/// <summary>One point on a simulated flight path.</summary>
public readonly record struct PathPoint(double Time, double Range, double Altitude, double Speed, double FlightPathAngle);

/// <summary>Outcome of one simulated flight.</summary>
public sealed record FlightResult(
    IReadOnlyList<PathPoint> Path,
    double MissDistance,
    double TerminalAngleDegrees,
    double FlightTime,
    double ManoeuvreEffort,
    double ClearanceViolation,
    bool Feasible);

/// <summary>
/// 2D flight simulation in the range-altitude plane and its optimizer.
/// </summary>
/// <remarks>
/// Physics: gravity plus quadratic drag, with a guidance law that commands a
/// flight-path angle in three phases (boost, midcourse climb, terminal dive).
/// Everything is a simulation; no hardware, no real trajectories.
/// </remarks>
public sealed class TrajectoryPlanner
{
    public const double Gravity = 9.81;

    /// <summary>Drag coefficient lumped with area and mass: a = -k*v^2.</summary>
    public double DragK { get; init; } = 2e-4;

    public double BoostAcceleration { get; init; } = 120.0;
    public double InitialSpeed { get; init; } = 25.0;

    /// <summary>Rate at which the vehicle can slew its flight-path angle, deg/s.</summary>
    public double MaxTurnRate { get; init; } = 60.0;

    public double TimeStep { get; init; } = 0.001;

    /// <summary>Genome bounds: launchElevation, boostDuration, climbAngle, diveRange, terminalAngle.</summary>
    public static (double[] lo, double[] hi) Bounds =>
        (new[] {  0.0, 0.1,  0.0, 0.1, 10.0 },
         new[] { 60.0, 2.0, 80.0, 0.9, 90.0 });

    public static string[] GeneNames =>
        new[] { "launchElevation", "boostDuration", "climbAngle", "diveRange", "terminalAngle" };

    /// <summary>
    /// Integrates the flight for a genome and returns the full outcome.
    /// </summary>
    public FlightResult Simulate(double[] genome, double targetRange, double targetAltitude, FlightConstraints c)
    {
        // TODO-4: integrate the flight.
        //
        // Unpack: launchElevation, boostDuration, climbAngle, diveRangeFraction,
        //         terminalAngle  (all per Bounds above)
        //
        // State: t, range x, altitude y, speed v, flight-path angle gamma.
        // Initialize x = 0, y = 0, v = InitialSpeed, gamma = launchElevation.
        //
        // Each step of TimeStep:
        //   commanded gamma:
        //       t < boostDuration            -> launchElevation
        //       x < diveRangeFraction*target -> climbAngle
        //       otherwise                    -> -terminalAngle   (diving)
        //
        //   slew gamma toward the command, limited to MaxTurnRate*dt per step, and
        //   accumulate |actual change| into manoeuvre effort.
        //
        //   acceleration along the path:
        //       thrust = (t < boostDuration) ? BoostAcceleration : 0
        //       v += (thrust - Gravity*sin(gamma) - DragK*v*v) * dt
        //       v  = max(v, 1.0)                 <- do not let it stall to zero
        //
        //   x += v*cos(gamma)*dt
        //   y += v*sin(gamma)*dt
        //
        //   clearance: violation = max(violation,
        //                  c.ObstacleProfile(x) + c.MinClearance - y)   when y is
        //              below the required height at that range
        //
        //   stop when y <= targetAltitude (impact) or t > c.MaxFlightTime.
        //
        // Then compute:
        //   missDistance     = |x_impact - targetRange|
        //   terminalAngle    = -gamma at impact, in degrees
        //   feasible         = clearance ok AND terminal angle within
        //                      [c.MinTerminalAngle, c.MaxTerminalAngle] AND
        //                      time <= MaxFlightTime AND effort <= MaxManoeuvreEffort
        //
        // Verify the integrator BEFORE enabling drag: set DragK = 0 and
        // BoostAcceleration = 0, and check the range against the closed form
        // v^2*sin(2*theta)/g. An integration bug looks exactly like an optimizer
        // that will not converge, and you will waste a day on the wrong component.
        throw new NotImplementedException("TODO-4: TrajectoryPlanner.Simulate");
    }

    /// <summary>
    /// Optimizes the 5-gene flight profile for a target, subject to constraints.
    /// </summary>
    public (double[] Genome, FlightResult Result) Optimize(
        double targetRange, double targetAltitude, FlightConstraints c,
        string algorithm, int budget, Rng rng)
    {
        // TODO-5: constrained optimization over the 5 genes.
        //
        // Objective: minimize miss distance. Constraints: clearance, terminal
        // angle, flight time, manoeuvre effort.
        //
        // Handle the constraints with a Project 7 method and JUSTIFY the choice
        // against at least one alternative you actually tested:
        //
        //   * Death penalty is a poor fit here for the same reason as in Project 7:
        //     the best solutions sit right against the clearance boundary, and
        //     giving every infeasible profile identical fitness discards exactly
        //     the gradient you need to approach it.
        //
        //   * Static penalty needs a coefficient with the right UNITS. Miss
        //     distance is in metres, clearance violation is in metres, terminal
        //     angle error is in degrees. Adding them naively means you have chosen
        //     an exchange rate between metres and degrees without noticing. Say
        //     what exchange rate you chose and why.
        //
        //   * Repair is attractive here: an infeasible terminal angle can be
        //     repaired directly by clamping the terminalAngle gene into the
        //     allowed band.
        //
        // Reuse a Project 4/5/9 optimizer. Five dimensions with strong parameter
        // interactions -- diveRange and terminalAngle are heavily coupled, since
        // diving later demands a steeper angle to hit the same point -- makes this
        // a good problem for DE.
        throw new NotImplementedException("TODO-5: TrajectoryPlanner.Optimize");
    }

    /// <summary>
    /// Closed-form drag-free range for a launch angle, used to verify the
    /// integrator in the TODO-4 hint.
    /// </summary>
    public static double BallisticRange(double speed, double elevationDegrees)
    {
        double rad = elevationDegrees * Math.PI / 180.0;
        return speed * speed * Math.Sin(2 * rad) / Gravity;
    }
}
