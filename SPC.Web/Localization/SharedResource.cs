// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.SharedResource, which is the embedded Resources/SharedResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the shared UI texts (Resources/SharedResource.resx is Spanish, the default; .en.resx is English).
/// Components use <c>@L["Key"]</c>.
/// </summary>
public sealed class SharedResource
{
}
