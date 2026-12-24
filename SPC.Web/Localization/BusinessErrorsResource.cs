// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.BusinessErrorsResource, which is the embedded Resources/BusinessErrorsResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the business API error texts, one resource name per code of <c>BusinessErrorCodes</c>
/// ("payments.allocation_exceeds_balance" is "ApiError_payments_allocation_exceeds_balance"). The default resx is
/// Spanish (the API text, with <c>{0}</c> placeholders for the error parameters); .en.resx is English.
/// </summary>
public sealed class BusinessErrorsResource
{
}
