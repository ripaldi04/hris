using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HRIS.Employee.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeStatusIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Employees_Status",
                table: "Employees",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Employees_Status",
                table: "Employees");
        }
    }
}
