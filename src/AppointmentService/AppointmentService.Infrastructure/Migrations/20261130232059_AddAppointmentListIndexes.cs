using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppointmentService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAppointmentListIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_appointments_doctor_id_appointment_date",
                table: "appointments",
                columns: new[] { "doctor_id", "appointment_date" });

            migrationBuilder.CreateIndex(
                name: "IX_appointments_patient_id_appointment_date",
                table: "appointments",
                columns: new[] { "patient_id", "appointment_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_appointments_doctor_id_appointment_date",
                table: "appointments");

            migrationBuilder.DropIndex(
                name: "IX_appointments_patient_id_appointment_date",
                table: "appointments");
        }
    }
}
