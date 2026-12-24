using System.ComponentModel.DataAnnotations;

namespace SPC.Web.Services.Models;

/// <summary>
/// DTO for updating an existing Customer
/// </summary>
public class UpdateCustomerDto
{
    [Required(ErrorMessage = "Validation_CompanyNameRequired")]
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(200, ErrorMessage = "Validation_MaxLength|{1}")]
    public string CompanyName { get; set; } = "";
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(200, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? TradeName { get; set; }
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(13, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? CUIT { get; set; }
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(300, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Address { get; set; }
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(100, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? City { get; set; }
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(100, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Province { get; set; }
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(10, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? PostalCode { get; set; }
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(50, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Phone { get; set; }
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(50, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Mobile { get; set; }
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(200, ErrorMessage = "Validation_MaxLength|{1}")]
    [EmailAddress(ErrorMessage = "Validation_Email")]
    public string? Email { get; set; }
    
    public int? TaxConditionId { get; set; }
    
    public int? SalesRepId { get; set; }
    
    public int? SalesZoneId { get; set; }
    
    [Range(0, 100, ErrorMessage = "Validation_Percent")]
    public decimal DiscountPercent { get; set; } = 0;
    
    [Range(0, double.MaxValue, ErrorMessage = "Validation_NonNegative")]
    public decimal CreditLimit { get; set; } = 0;
    
    // DataAnnotations fills {1} with the maximum length of the attribute; the resource text uses {0} (see ValidationMessageTexts).
    [StringLength(500, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Notes { get; set; }
}
