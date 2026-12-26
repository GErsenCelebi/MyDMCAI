using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyDmc.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddIsRevenueToTourService : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsRevenue",
                table: "TourServices",
                type: "bit",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsRevenue",
                table: "TourServices");
        }
    }
}
