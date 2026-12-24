// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.StockResource, which is the embedded Resources/StockResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the stock screen texts (Resources/StockResource.resx is Spanish, the default; .en.resx is English).
/// Components use <c>@T["Key"]</c>.
/// </summary>
public sealed class StockResource
{
}
