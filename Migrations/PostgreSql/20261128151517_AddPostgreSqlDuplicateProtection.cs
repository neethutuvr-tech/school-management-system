using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolManagement.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class AddPostgreSqlDuplicateProtection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Teachers_Email",
                schema: "public",
                table: "Teachers",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Students_AdmissionNumber",
                schema: "public",
                table: "Students",
                column: "AdmissionNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Classes_ClassName_Section",
                schema: "public",
                table: "Classes",
                columns: new[] { "ClassName", "Section" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Teachers_Email",
                schema: "public",
                table: "Teachers");

            migrationBuilder.DropIndex(
                name: "IX_Students_AdmissionNumber",
                schema: "public",
                table: "Students");

            migrationBuilder.DropIndex(
                name: "IX_Classes_ClassName_Section",
                schema: "public",
                table: "Classes");
        }
    }
}
