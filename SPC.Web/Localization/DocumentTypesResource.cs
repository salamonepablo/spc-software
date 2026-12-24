// Namespace SPC.Web on purpose: with ResourcesPath "Resources" the localizer resolves
// SPC.Web.Resources.DocumentTypesResource, which is the embedded Resources/DocumentTypesResource.resx.
namespace SPC.Web;

/// <summary>
/// Marker type of the document type names (Resources/DocumentTypesResource.resx is Spanish, the default; .en.resx is English).
/// Keys <c>DocType_{code}</c> name the document types the API sends as stable codes, keys <c>Movement_{shortCode}</c>
/// name the current account movement types.
/// </summary>
public sealed class DocumentTypesResource
{
}
