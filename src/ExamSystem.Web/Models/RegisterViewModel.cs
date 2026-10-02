using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

public class RegisterViewModel
{
    [Required]
    [MaxLength(200)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Required]
    [Display(Name = "I am registering as")]
    public string Role { get; set; } = string.Empty;

    // Only required when Role is "Student". Checked in the controller, not here,
    // since a data annotation alone can't express "required depending on another field."
    [MaxLength(50)]
    [Display(Name = "Registration number")]
    public string? RegistrationNumber { get; set; }
}