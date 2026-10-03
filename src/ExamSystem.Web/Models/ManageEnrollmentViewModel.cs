namespace ExamSystem.Web.Models;

public class ManageEnrollmentViewModel
{
    public int ExamId { get; set; }
    public string ExamTitle { get; set; } = string.Empty;
    public bool EnrollmentRestricted { get; set; }
    public List<EnrollmentRowViewModel> Enrollments { get; set; } = new();
}

public class EnrollmentRowViewModel
{
    public string? Email { get; set; }
    public string? RegistrationNumber { get; set; }
}