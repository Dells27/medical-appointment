using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalRecordService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPatientNameAndDoctorIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "patient_name",
                table: "medical_records",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_medical_records_doctor_id",
                table: "medical_records",
                column: "doctor_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_medical_records_doctor_id",
                table: "medical_records");

            migrationBuilder.DropColumn(
                name: "patient_name",
                table: "medical_records");
        }
    }
}
