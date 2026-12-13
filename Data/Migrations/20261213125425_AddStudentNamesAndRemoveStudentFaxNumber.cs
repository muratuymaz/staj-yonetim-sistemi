using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StajYonetimSistemi.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentNamesAndRemoveStudentFaxNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE DocumentReadResults SET EmployerFaxNumber = (SELECT Students.FaxNumber FROM Documents JOIN Students ON Students.Id = Documents.StudentId WHERE Documents.Id = DocumentReadResults.DocumentId) WHERE EmployerFaxNumber IS NULL AND EXISTS (SELECT 1 FROM Documents JOIN Students ON Students.Id = Documents.StudentId WHERE Documents.Id = DocumentReadResults.DocumentId AND Students.FaxNumber IS NOT NULL);");
            migrationBuilder.DropColumn(
                name: "FaxNumber",
                table: "Students");

            migrationBuilder.AddColumn<string>(
                name: "LastName",
                table: "Students",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FirstName",
                table: "Students",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FirstName",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "LastName",
                table: "Students");

            migrationBuilder.AddColumn<string>(
                name: "FaxNumber",
                table: "Students",
                type: "TEXT",
                nullable: true);
        }
    }
}
