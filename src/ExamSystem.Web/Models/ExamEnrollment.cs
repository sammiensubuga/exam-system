using System.ComponentModel.DataAnnotations;

namespace ExamSystem.Web.Models;

// One row per student a teacher has explicitly allowed into an exam.
// Only consulted when the exam's own EnrollmentRestricted flag is on;
// otherwise an exam behaves exactly as it always has, open to the code alone.
public class ExamEnrollment
{
    public int Id { get; set; }

    public int ExamId { get; set; }
    public Exam? Exam { get; set; }

    // Stored as the email the teacher typed in, not a UserId, so a teacher can
    // enroll a student before that student has even registered yet.
    // Optional: a row may instead (or also) carry a RegistrationNumber.
    [MaxLength(256)]
    public string? StudentEmail { get; set; }

    // Alternative match key. Lets a teacher enroll by reg number straight from a
    // university class list, without needing to know each student's exact login email.
    [MaxLength(50)]
    public string? RegistrationNumber { get; set; }
}