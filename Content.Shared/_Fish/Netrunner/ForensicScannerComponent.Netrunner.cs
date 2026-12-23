using Robust.Shared.GameStates;

#pragma warning disable IDE0130 // Fish-edit: Расширяем ForensicScannerComponent в папке форка для хранения следов нетраннера.
namespace Content.Shared.Forensics.Components;

public sealed partial class ForensicScannerComponent
{
    /// <summary>
    /// List of confirmed netrunner intervention records found on the scanned entity.
    /// </summary>
    [AutoNetworkedField]
    public List<string> NetrunnerAnomalies = [];
}
