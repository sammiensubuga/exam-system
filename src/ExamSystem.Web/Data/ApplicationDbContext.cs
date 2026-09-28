using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using ExamSystem.Web.Models;
using Microsoft.AspNetCore.Identity;

namespace ExamSystem.Web.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<IdentityUser, IdentityRole, string>(options)
{
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<Option> Options => Set<Option>();
    public DbSet<Attempt> Attempts => Set<Attempt>();
    public DbSet<Answer> Answers => Set<Answer>();
    public DbSet<ProctorEvent> ProctorEvents => Set<ProctorEvent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // ---- Exam ----
        builder.Entity<Exam>(entity =>
        {
            // Teacher is a required FK to AspNetUsers. Deleting a user must not
            // cascade-delete their exams, so Restrict.
            entity.HasOne(e => e.Teacher)
                  .WithMany()
                  .HasForeignKey(e => e.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);

            // Access codes must be unique across all exams.
            entity.HasIndex(e => e.AccessCode).IsUnique();

            // Deleting an Exam cascades to its Questions and Attempts.
            entity.HasMany(e => e.Questions)
                  .WithOne(q => q.Exam)
                  .HasForeignKey(q => q.ExamId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.Attempts)
                  .WithOne(a => a.Exam)
                  .HasForeignKey(a => a.ExamId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // ---- Question ----
        builder.Entity<Question>(entity =>
        {
            // Deleting a Question cascades to its Options.
            entity.HasMany(q => q.Options)
                  .WithOne(o => o.Question)
                  .HasForeignKey(o => o.QuestionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // ---- Attempt ----
        builder.Entity<Attempt>(entity =>
        {
            // One attempt per student per exam.
            entity.HasIndex(a => new { a.ExamId, a.StudentId }).IsUnique();

            // Deleting a user must not cascade-delete their attempts.
            entity.HasOne(a => a.Student)
                  .WithMany()
                  .HasForeignKey(a => a.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);

            // Deleting an Attempt cascades to its Answers and ProctorEvents.
            entity.HasMany(a => a.Answers)
                  .WithOne(ans => ans.Attempt)
                  .HasForeignKey(ans => ans.AttemptId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(a => a.ProctorEvents)
                  .WithOne(pe => pe.Attempt)
                  .HasForeignKey(pe => pe.AttemptId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // ---- Answer ----
        // Answer is reachable from Exam via two paths: Exam -> Attempt -> Answer,
        // and Exam -> Question -> Answer (plus a third via Option). SQL Server
        // rejects multiple cascade paths to the same table, so the Attempt path
        // above stays Cascade (that's the one that should actually delete
        // Answers), and these two are Restrict instead.
        builder.Entity<Answer>(entity =>
        {
            // One answer per question per attempt. Autosave upserts, and this index guarantees
            // that two racing requests can never leave a student with duplicate rows.
            entity.HasIndex(ans => new { ans.AttemptId, ans.QuestionId }).IsUnique();
            entity.HasOne(ans => ans.Question)
                  .WithMany()
                  .HasForeignKey(ans => ans.QuestionId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(ans => ans.SelectedOption)
                  .WithMany()
                  .HasForeignKey(ans => ans.SelectedOptionId)
                  .OnDelete(DeleteBehavior.Restrict);
        });
    }
}