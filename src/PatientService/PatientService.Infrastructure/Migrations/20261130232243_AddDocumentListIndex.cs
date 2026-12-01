using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PatientService.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentListIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_medical_documents_patient_id",
                table: "medical_documents");

            migrationBuilder.CreateIndex(
                name: "IX_medical_documents_patient_id_uploaded_at",
                table: "medical_documents",
                columns: new[] { "patient_id", "uploaded_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_medical_documents_patient_id_uploaded_at",
                table: "medical_documents");

            migrationBuilder.CreateIndex(
                name: "IX_medical_documents_patient_id",
                table: "medical_documents",
                column: "patient_id");
        }
    }
}
