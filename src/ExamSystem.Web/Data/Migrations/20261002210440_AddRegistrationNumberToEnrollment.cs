using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExamSystem.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRegistrationNumberToEnrollment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExamEnrollments_ExamId_StudentEmail",
                table: "ExamEnrollments");

            migrationBuilder.AlterColumn<string>(
                name: "StudentEmail",
                table: "ExamEnrollments",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationNumber",
                table: "ExamEnrollments",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExamEnrollments_ExamId_StudentEmail",
                table: "ExamEnrollments",
                columns: new[] { "ExamId", "StudentEmail" },
                unique: true,
                filter: "[StudentEmail] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExamEnrollments_ExamId_StudentEmail",
                table: "ExamEnrollments");

            migrationBuilder.DropColumn(
                name: "RegistrationNumber",
                table: "ExamEnrollments");

            migrationBuilder.AlterColumn<string>(
                name: "StudentEmail",
                table: "ExamEnrollments",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExamEnrollments_ExamId_StudentEmail",
                table: "ExamEnrollments",
                columns: new[] { "ExamId", "StudentEmail" },
                unique: true);
        }
    }
}
