using System.ComponentModel.DataAnnotations;

namespace SPC.Web.Services.Models;

/// <summary>
/// DTO for updating an existing Customer
/// </summary>
public class UpdateCustomerDto
{
    [Required(ErrorMessage = "Validation_CompanyNameRequired")]
    [StringLength(200, ErrorMessage = "Validation_MaxLength|{1}")]
    public string CompanyName { get; set; } = "";
    
    [StringLength(200, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? TradeName { get; set; }
    
    [StringLength(13, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? CUIT { get; set; }
    
    [StringLength(300, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Address { get; set; }
    
    [StringLength(100, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? City { get; set; }
    
    [StringLength(100, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Province { get; set; }
    
    [StringLength(10, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? PostalCode { get; set; }
    
    [StringLength(50, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Phone { get; set; }
    
    [StringLength(50, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Mobile { get; set; }
    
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
    
    [StringLength(500, ErrorMessage = "Validation_MaxLength|{1}")]
    public string? Notes { get; set; }
}
