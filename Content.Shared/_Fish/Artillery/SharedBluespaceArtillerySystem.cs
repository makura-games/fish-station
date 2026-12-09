using System.Numerics;
using Content.Shared._Sunrise.BluespaceArtillery;

namespace Content.Shared._Fish.Artillery;

public abstract partial class SharedBluespaceArtillerySystem : EntitySystem
{
    public const string DefaultExplosionType = "DefaultStandardEffect";

    /// <summary>
    /// Максимальная полуширина области поиска масс-сканера (совпадает с MapGridControl.MaxRadarRange).
    /// </summary>
    public const float MaxRadarRange = 256f * 10f;

    /// <summary>
    /// Вектор максимального радиуса поиска масс-сканера для AABB-проверок.
    /// </summary>
    public static readonly Vector2 MaxRadarRangeVector = new(MaxRadarRange, MaxRadarRange);

    public static readonly IReadOnlyList<BluespaceArtilleryFireMode> DefaultFireModes =
    [
        new()
        {
            Name = "bluespace-artillery-mode-he",
            ExplosionType = "BluespaceArtilleryHE",
            TotalIntensity = 2000f,
            IntensitySlope = 15f,
            MaxIntensity = 80f,
            TileBreakScale = 1.5f,
            CanCreateVacuum = true,
        },
        new()
        {
            Name = "bluespace-artillery-mode-frag",
            ExplosionType = "BluespaceArtilleryFrag",
            TotalIntensity = 1700f,
            IntensitySlope = 5f,
            MaxIntensity = 25f,
            TileBreakScale = 1f,
            CanCreateVacuum = false,
        },
        new()
        {
            Name = "bluespace-artillery-mode-cluster",
            ExplosionType = "BluespaceArtilleryCluster",
            TotalIntensity = 3300f,
            IntensitySlope = 15f,
            MaxIntensity = 15f,
            TileBreakScale = 0.5f,
            CanCreateVacuum = false,
        },
    ];

    public IReadOnlyList<BluespaceArtilleryFireMode> GetFireModes(BluespaceArtilleryConsoleComponent console)
    {
        return console.FireModes.Count > 0 ? console.FireModes : DefaultFireModes;
    }

    public bool TryGetSelectedFireMode(BluespaceArtilleryConsoleComponent console, out BluespaceArtilleryFireMode mode)
    {
        var modes = GetFireModes(console);
        if (modes.Count == 0)
        {
            mode = new BluespaceArtilleryFireMode();
            return false;
        }

        var index = Math.Clamp(console.SelectedFireMode, 0, modes.Count - 1);
        mode = modes[index];
        return true;
    }

    /// <summary>
    /// Оценка радиуса взрыва в вакууме по формуле усечённого конуса (аналогично ExplosionSystem.IntensityToRadius).
    /// </summary>
    public static float CalculatePreviewRadius(float totalIntensity, float slope, float maxIntensity)
    {
        if (totalIntensity <= 0f || slope <= 0f)
            return 0f;

        if (maxIntensity <= 0f)
            return MathF.Cbrt(3f * totalIntensity / (slope * MathF.PI));

        var r0 = maxIntensity / slope;
        var v0 = slope * MathF.PI / 3f * MathF.Pow(r0, 3);

        if (totalIntensity <= v0)
            return MathF.Cbrt(3f * totalIntensity / (slope * MathF.PI));

        return r0 * (MathF.Sqrt(12f * totalIntensity / v0 - 3f) / 6f + 0.5f);
    }
}
