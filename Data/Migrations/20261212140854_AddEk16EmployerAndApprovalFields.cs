using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StajYonetimSistemi.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEk16EmployerAndApprovalFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FaxNumber",
                table: "Students",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EngineerGraduationDepartment",
                table: "Documents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AdvisorApprovalAreaFilled",
                table: "DocumentReadResults",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EmployeeCount",
                table: "DocumentReadResults",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmployerEmail",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmployerFaxNumber",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmployerOrAuthorizedPerson",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmployerPhoneNumber",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "EmployerSignaturePresent",
                table: "DocumentReadResults",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "EmployerStampPresent",
                table: "DocumentReadResults",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmployerWebsite",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EngineerCount",
                table: "DocumentReadResults",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceivesPay",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "StudentApprovalAreaFilled",
                table: "DocumentReadResults",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WeekendWork",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkplaceName",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FaxNumber",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "EngineerGraduationDepartment",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "AdvisorApprovalAreaFilled",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EmployeeCount",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EmployerEmail",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EmployerFaxNumber",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EmployerOrAuthorizedPerson",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EmployerPhoneNumber",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EmployerSignaturePresent",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EmployerStampPresent",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EmployerWebsite",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "EngineerCount",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "ReceivesPay",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "StudentApprovalAreaFilled",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "WeekendWork",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "WorkplaceName",
                table: "DocumentReadResults");
        }
    }
}
