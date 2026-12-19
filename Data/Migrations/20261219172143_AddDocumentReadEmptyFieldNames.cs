using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StajYonetimSistemi.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentReadEmptyFieldNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EmptyFieldNames",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UncheckedEmployerFieldNames",
                table: "DocumentReadResults",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmptyFieldNames",
                table: "DocumentReadResults");

            migrationBuilder.DropColumn(
                name: "UncheckedEmployerFieldNames",
                table: "DocumentReadResults");
        }
    }
}
