using System.ComponentModel.DataAnnotations;

namespace SPC.Web.Services.Models;

/// <summary>
/// DTO for updating an existing Product
/// </summary>
public class UpdateProductDto
{
    [Required(ErrorMessage = "Validation_CodeRequired")]
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(50, ErrorMessage = "Validation_MaxLength|{1}")]
    public string Code { get; set; } = "";
    
    [Required(ErrorMessage = "Validation_DescriptionRequired")]
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(300, ErrorMessage = "Validation_MaxLength|{1}")]
    public string Description { get; set; } = "";
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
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
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(500, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Notes { get; set; }
}
