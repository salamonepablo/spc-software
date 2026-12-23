// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.InvoicesResource, which is the embedded Resources/InvoicesResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the invoices, credit notes and debit notes UI texts (Resources/InvoicesResource.resx is Spanish,
/// the default; .en.resx is English). Components use <c>@T["Key"]</c>.
/// </summary>
public sealed class InvoicesResource
{
}
