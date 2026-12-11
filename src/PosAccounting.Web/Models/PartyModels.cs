using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Web.Models;

public class PartyEditViewModel
{
    public int? Id { get; set; }
    [StringLength(20)] public string? Code { get; set; }
    [Required, StringLength(150)] public string Name { get; set; } = "";
    [StringLength(150), Display(Name = "Contact person")] public string? ContactPerson { get; set; }
    [StringLength(30)] public string? Phone { get; set; }
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    [StringLength(300)] public string? Address { get; set; }
    [StringLength(100)] public string? City { get; set; }
    [StringLength(50), Display(Name = "Tax number (NTN/STRN)")] public string? TaxNumber { get; set; }
    [Range(0, 999999999), Display(Name = "Credit limit")] public decimal CreditLimit { get; set; }
    [Range(0, 365), Display(Name = "Payment terms (days)")] public int PaymentTermsDays { get; set; }
    [StringLength(500)] public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
}

public class PartyListItem
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public string? City { get; set; }
    public decimal CreditLimit { get; set; }
    public decimal Balance { get; set; }
    public bool IsActive { get; set; }
    public bool IsWalkIn { get; set; }
}

public class PaymentFormViewModel
{
    public int PartyId { get; set; }
    public string PartyName { get; set; } = "";
    public decimal Outstanding { get; set; }
    [Range(0.01, 999999999)] public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    [Display(Name = "Cash or bank account")] public int? AccountId { get; set; }
    [Display(Name = "Apply first to invoice")] public int? DocumentId { get; set; }
    [StringLength(100)] public string? Reference { get; set; }
    [StringLength(500)] public string? Notes { get; set; }
    public DateTime Date { get; set; } = DateTime.Now;
    public List<SelectListItem> Accounts { get; set; } = new();
    public List<SelectListItem> Documents { get; set; } = new();
}
