// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.CurrentAccountResource, which is the embedded Resources/CurrentAccountResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the current account screen texts (Resources/CurrentAccountResource.resx is Spanish, the default; .en.resx is English).
/// Components use <c>@T["Key"]</c>.
/// </summary>
public sealed class CurrentAccountResource
{
}
