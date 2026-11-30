using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DoctorService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemoveDoctorPhotoUrl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "photo_url",
                table: "doctors");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "photo_url",
                table: "doctors",
                type: "text",
                nullable: true);
        }
    }
}
