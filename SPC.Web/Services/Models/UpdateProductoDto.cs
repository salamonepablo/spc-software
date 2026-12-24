using System.ComponentModel.DataAnnotations;

namespace SPC.Web.Services.Models;

/// <summary>
/// DTO for updating an existing Product
/// </summary>
public class UpdateProductDto
{
    [Required(ErrorMessage = "Validation_CodeRequired")]
    [StringLength(50, ErrorMessage = "Validation_MaxLength|{1}")]
    public string Code { get; set; } = "";
    
    [Required(ErrorMessage = "Validation_DescriptionRequired")]
    [StringLength(300, ErrorMessage = "Validation_MaxLength|{1}")]
    public string Description { get; set; } = "";
    
    [StringLength(100, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? SupplierCode { get; set; }
    
    public int? CategoryId { get; set; }
    
    public int? UnitOfMeasureId { get; set; }
    
    [Range(0, double.MaxValue, ErrorMessage = "Validation_NonNegative")]
    public decimal SalePrice { get; set; } = 0;
    
    [Range(0, double.MaxValue, ErrorMessage = "Validation_NonNegative")]
    public decimal CostPrice { get; set; } = 0;
    
    [Range(0, 100, ErrorMessage = "Validation_Percent")]
    public decimal VATPercent { get; set; } = 21;
    
    [Range(0, int.MaxValue, ErrorMessage = "Validation_NonNegative")]
    public int MinimumStock { get; set; } = 0;
    
    [StringLength(500, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Notes { get; set; }
}
