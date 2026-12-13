using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StajYonetimSistemi.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropStudentFullName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
WITH RECURSIVE NameParts(Id, FullName, Position, LastSpace) AS (
    SELECT Id, trim(FullName), 1, 0 FROM Students
    UNION ALL
    SELECT Id, FullName, Position + 1,
           CASE WHEN substr(FullName, Position, 1) = ' ' THEN Position ELSE LastSpace END
    FROM NameParts WHERE Position <= length(FullName)
), ParsedNames AS (
    SELECT Id, FullName, max(LastSpace) AS SplitAt FROM NameParts GROUP BY Id
)
UPDATE Students
SET FirstName = CASE WHEN FirstName IS NOT NULL AND trim(FirstName) <> '' THEN FirstName
                     WHEN (SELECT SplitAt FROM ParsedNames WHERE ParsedNames.Id = Students.Id) = 0
                         THEN trim(Students.FullName)
                     ELSE trim(substr(trim(Students.FullName), 1,
                         (SELECT SplitAt FROM ParsedNames WHERE ParsedNames.Id = Students.Id) - 1)) END,
    LastName = CASE WHEN LastName IS NOT NULL AND trim(LastName) <> '' THEN LastName
                    WHEN (SELECT SplitAt FROM ParsedNames WHERE ParsedNames.Id = Students.Id) = 0 THEN ''
                    ELSE trim(substr(trim(Students.FullName),
                        (SELECT SplitAt FROM ParsedNames WHERE ParsedNames.Id = Students.Id) + 1)) END;");

            migrationBuilder.DropColumn(
                name: "FullName",
                table: "Students");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FullName",
                table: "Students",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }
    }
}
