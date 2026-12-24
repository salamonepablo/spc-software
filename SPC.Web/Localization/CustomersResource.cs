// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.CustomersResource, which is the embedded Resources/CustomersResource.resx.
namespace SPC.Web
{
    /// <summary>
    /// Marker type of the customers screens texts (Resources/CustomersResource.resx is Spanish, the default;
    /// .en.resx is English). Pages use <c>@T["Key"]</c>.
    /// </summary>
    public sealed class CustomersResource
    {
    }
}
