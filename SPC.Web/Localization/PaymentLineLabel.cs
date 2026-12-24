using Microsoft.Extensions.Localization;

namespace SPC.Web.Localization;

/// <summary>
/// Label of the payment line (<c>AppliesTo</c>) shared by the payments list and detail so both name it the same way:
/// "Billing" and "Budget" are translated; any other value is shown as the API sent it and an empty one as "—", never
/// silently as one of the two lines.
/// </summary>
public static class PaymentLineLabel
{
    public const string Neutral = "—";

    public static string Of(IStringLocalizer localizer, string? appliesTo) => appliesTo switch
    {
        "Billing" => localizer["Line_Billing"],
        "Budget" => localizer["Line_Budget"],
        _ => string.IsNullOrWhiteSpace(appliesTo) ? Neutral : appliesTo
    };
}
