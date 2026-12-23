using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;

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

namespace SPC.Web.Localization
{
    /// <summary>
    /// The customers and products request DTOs carry their Spanish validation messages in the attributes. This maps
    /// them to resource names (Validation_*) of the screen group so the pages show them in the request language.
    /// </summary>
    public static partial class DtoValidationTexts
    {
        private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
        {
            ["Debe ser mayor o igual a 0"] = "Validation_NonNegative",
            ["Debe estar entre 0 y 100"] = "Validation_Percent",
            ["Email inválido"] = "Validation_Email",
            ["La Razón Social es requerida"] = "Validation_CompanyNameRequired",
            ["El código es requerido"] = "Validation_CodeRequired",
            ["La descripción es requerida"] = "Validation_DescriptionRequired"
        };

        [GeneratedRegex(@"^Máximo (?<length>\d+) caracteres$")]
        private static partial Regex MaxLength();

        /// <summary>The resource name (and its argument) of a known DTO message; null for any other message.</summary>
        public static (string Name, string? Argument)? Find(string message)
        {
            var maxLength = MaxLength().Match(message);
            if (maxLength.Success)
            {
                return ("Validation_MaxLength", maxLength.Groups["length"].Value);
            }

            return Names.TryGetValue(message, out var name) ? (name, null) : null;
        }

        /// <summary>The message in the language of the localizer; unknown messages are returned as they are.</summary>
        public static string Translate(IStringLocalizer localizer, string message)
        {
            var known = Find(message);
            if (known is null)
            {
                return message;
            }

            var text = known.Value.Argument is null
                ? localizer[known.Value.Name]
                : localizer[known.Value.Name, known.Value.Argument];
            return text.ResourceNotFound ? message : text.Value;
        }
    }
}
