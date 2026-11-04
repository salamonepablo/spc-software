namespace SPC.API.Services;

/// <summary>
/// Company data printed on documents. Defaults are the legacy QUILPLAC values.
/// </summary>
public sealed class CompanyPrintOptions
{
    public const string SectionName = "Company";

    public string Name { get; set; } = "QUILPLAC S.A.";
    public string AddressLine { get; set; } = "Andrés Baranda 520 - CP (1878) - Quilmes";
    public string ProvinceLine { get; set; } = "Pcia. Buenos Aires";
    public string Phone { get; set; } = "4257-5875";
    public string Cuit { get; set; } = "30-70843254-3";
    public string GrossIncomeNumber { get; set; } = "30-70843254-3";
    public string ActivityStartDate { get; set; } = "11-06-2003";
    public string VatCondition { get; set; } = "I.V.A. Responsable Inscripto";
    public string Website { get; set; } = "www.quilplac.com";
    public string LogoPath { get; set; } = "Assets/Quilplac.jpg";
}
