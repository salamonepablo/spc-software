// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.UsersResource, which is the embedded Resources/UsersResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the users administration screen texts (Resources/UsersResource.resx is Spanish, the default; .en.resx is English).
/// Components use <c>@T["Key"]</c>.
/// </summary>
public sealed class UsersResource
{
}
