// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.ProductsResource, which is the embedded Resources/ProductsResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the products screens texts (Resources/ProductsResource.resx is Spanish, the default;
/// .en.resx is English). Pages use <c>@T["Key"]</c>.
/// </summary>
public sealed class ProductsResource
{
}
