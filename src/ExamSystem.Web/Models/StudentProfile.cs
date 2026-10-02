using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

// One row per registered user, created at signup. Kept separate from IdentityUser
// itself, rather than extending it, so nothing about how Identity, UserManager,
// or the existing seeded accounts work has to change.
public class StudentProfile
{
    public int Id { get; set; }

    // FK to AspNetUsers.Id. One profile per user, enforced by a unique index.
    public string UserId { get; set; } = string.Empty;

    [MaxLength(200)]
    public string FullName { get; set; } = string.Empty;

    // Only meaningful for students. Left null for teacher and admin accounts.
    [MaxLength(50)]
    public string? RegistrationNumber { get; set; }
}