// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.PaymentsResource, which is the embedded Resources/PaymentsResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the payments, including the shared payment components (balance block and allocation picker) screen texts (Resources/PaymentsResource.resx is Spanish, the default; .en.resx is English).
/// Components use <c>@T["Key"]</c>.
/// </summary>
public sealed class PaymentsResource
{
}
