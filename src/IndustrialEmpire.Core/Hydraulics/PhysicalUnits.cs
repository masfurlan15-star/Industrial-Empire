namespace IndustrialEmpire.Core.Hydraulics;

/// <summary>
/// Centralized SI physical constants for incompressible industrial water hydraulics (20 °C reference).
/// All internal simulation math operates strictly in SI units (m, m³, m³/s, Pa, kg, s, W, J).
/// </summary>
public static class PhysicalConstants
{
    /// <summary>Standard gravitational acceleration (m/s²).</summary>
    public const double StandardGravity = 9.80665;

    /// <summary>Standard sea-level atmospheric pressure (Pa absolute).</summary>
    public const double AtmosphericPressurePa = 101_325.0;

    /// <summary>Water density at 20 °C, 1 atm (kg/m³).</summary>
    public const double WaterDensity20C = 998.2;

    /// <summary>Water kinematic viscosity at 20 °C (m²/s).</summary>
    public const double WaterKinematicViscosity20C = 1.004e-6;

    /// <summary>Water saturation vapor pressure at 20 °C (Pa absolute). Used only for simplified low-suction heuristics.</summary>
    public const double WaterVaporPressure20CPa = 2_339.0;

    /// <summary>Default electric motor electromechanical efficiency factor (dimensionless).</summary>
    public const double DefaultMotorEfficiency = 0.92;
}

/// <summary>
/// Immutable physical fluid properties in SI units.
/// </summary>
public sealed record FluidProperties(
    string Name,
    double DensityKgPerM3,
    double KinematicViscosityM2PerS,
    double VaporPressureAbsPa)
{
    public static FluidProperties IndustrialWater20C { get; } = new(
        "Industrial Water (20 °C)",
        PhysicalConstants.WaterDensity20C,
        PhysicalConstants.WaterKinematicViscosity20C,
        PhysicalConstants.WaterVaporPressure20CPa);

    public double SpecificWeightNPerM3 => DensityKgPerM3 * PhysicalConstants.StandardGravity;

    public void Validate()
    {
        PhysicalValidation.RequirePositive(DensityKgPerM3, nameof(DensityKgPerM3));
        PhysicalValidation.RequirePositive(KinematicViscosityM2PerS, nameof(KinematicViscosityM2PerS));
        PhysicalValidation.RequireNonNegative(VaporPressureAbsPa, nameof(VaporPressureAbsPa));
    }
}

/// <summary>
/// Centralized, explicit conversions between internal SI quantities and engineering presentation units.
/// Explicitly separates total hydraulic head (m), gauge pressure (Pa / bar), and absolute pressure (Pa abs).
/// </summary>
public static class UnitConversions
{
    public static double FlowM3sToM3h(double flowM3s) => flowM3s * 3600.0;
    public static double FlowM3hToM3s(double flowM3h) => flowM3h / 3600.0;

    public static double FlowM3sToLitersPerSec(double flowM3s) => flowM3s * 1000.0;
    public static double LitersPerSecToFlowM3s(double litersPerSec) => litersPerSec / 1000.0;

    public static double PaToBar(double pascals) => pascals * 1e-5;
    public static double BarToPa(double bar) => bar * 1e5;

    public static double PaToKPa(double pascals) => pascals * 1e-3;
    public static double KPaToPa(double kpa) => kpa * 1e3;

    public static double WattsToKilowatts(double watts) => watts * 1e-3;
    public static double KilowattsToWatts(double kilowatts) => kilowatts * 1e3;

    public static double JoulesToKilowattHours(double joules) => joules / 3_600_000.0;
    public static double KilowattHoursToJoules(double kwh) => kwh * 3_600_000.0;

    /// <summary>
    /// Converts total piezometric hydraulic head H (m) at node elevation z (m) to gauge pressure (Pa):
    /// P_gauge = rho * g * (H - z).
    /// </summary>
    public static double HydraulicHeadToGaugePressurePa(
        double hydraulicHeadM,
        double elevationM,
        double densityKgPerM3 = PhysicalConstants.WaterDensity20C) =>
        densityKgPerM3 * PhysicalConstants.StandardGravity * (hydraulicHeadM - elevationM);

    /// <summary>
    /// Converts gauge pressure (Pa) at node elevation z (m) to total hydraulic head H (m):
    /// H = z + P_gauge / (rho * g).
    /// </summary>
    public static double GaugePressurePaToHydraulicHead(
        double gaugePressurePa,
        double elevationM,
        double densityKgPerM3 = PhysicalConstants.WaterDensity20C)
    {
        PhysicalValidation.RequirePositive(densityKgPerM3, nameof(densityKgPerM3));
        return elevationM + gaugePressurePa / (densityKgPerM3 * PhysicalConstants.StandardGravity);
    }

    public static double GaugeToAbsolutePressurePa(
        double gaugePressurePa,
        double atmosphericPressurePa = PhysicalConstants.AtmosphericPressurePa) =>
        atmosphericPressurePa + gaugePressurePa;

    public static double AbsoluteToGaugePressurePa(
        double absolutePressurePa,
        double atmosphericPressurePa = PhysicalConstants.AtmosphericPressurePa) =>
        absolutePressurePa - atmosphericPressurePa;

    /// <summary>
    /// Converts fluid column pressure head (m of fluid) to gauge pressure (Pa).
    /// </summary>
    public static double PressureHeadMetersToPa(
        double pressureHeadM,
        double densityKgPerM3 = PhysicalConstants.WaterDensity20C) =>
        densityKgPerM3 * PhysicalConstants.StandardGravity * pressureHeadM;

    /// <summary>
    /// Converts gauge pressure (Pa) to pressure head (m of fluid).
    /// </summary>
    public static double PaToPressureHeadMeters(
        double gaugePressurePa,
        double densityKgPerM3 = PhysicalConstants.WaterDensity20C)
    {
        PhysicalValidation.RequirePositive(densityKgPerM3, nameof(densityKgPerM3));
        return gaugePressurePa / (densityKgPerM3 * PhysicalConstants.StandardGravity);
    }
}

/// <summary>
/// Strict numerical and physical bounds validation helpers rejecting NaN, Infinity, and invalid quantities.
/// </summary>
public static class PhysicalValidation
{
    public static void RequireFinite(double value, string paramName)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"Physical parameter '{paramName}' must be finite.");
        }
    }

    public static void RequirePositive(double value, string paramName)
    {
        RequireFinite(value, paramName);
        if (value <= 0.0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"Physical parameter '{paramName}' must be strictly positive.");
        }
    }

    public static void RequireNonNegative(double value, string paramName)
    {
        RequireFinite(value, paramName);
        if (value < 0.0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"Physical parameter '{paramName}' must be non-negative.");
        }
    }

    public static void RequireInRange(double value, double min, double max, string paramName)
    {
        RequireFinite(value, paramName);
        if (value < min || value > max)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"Physical parameter '{paramName}' must lie within [{min}, {max}].");
        }
    }
}
