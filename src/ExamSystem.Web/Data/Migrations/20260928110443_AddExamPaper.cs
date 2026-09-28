using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExamSystem.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExamPaper : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaperFileName",
                table: "Exams",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaperPath",
                table: "Exams",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaperFileName",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "PaperPath",
                table: "Exams");
        }
    }
}
