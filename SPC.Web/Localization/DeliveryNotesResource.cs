// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.DeliveryNotesResource, which is the embedded Resources/DeliveryNotesResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the delivery notes screen texts (Resources/DeliveryNotesResource.resx is Spanish, the default; .en.resx is English).
/// Components use <c>@R["Key"]</c>.
/// </summary>
public sealed class DeliveryNotesResource
{
}
