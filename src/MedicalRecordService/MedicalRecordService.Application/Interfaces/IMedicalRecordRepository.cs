using MedicalRecordService.Application.DTOs;
using MedicalRecordService.Domain.Entities;

namespace MedicalRecordService.Application.Interfaces
{
    public interface IMedicalRecordRepository
    {
        Task<MedicalRecord?> GetByIdAsync(Guid Id);
        Task<MedicalRecord?> GetByAppointmentIdAsync(Guid id);
        // Paginated, newest consultation first
        Task<PagedResult<MedicalRecord>> GetByPatientIdAsync(Guid patientId, PageRequest page);
        Task<PagedResult<MedicalRecord>> GetByDoctorIdAsync(Guid doctorId, PageRequest page);
        Task<int> CountPendingNotesAsync(Guid doctorId);
        Task AddAsync(MedicalRecord record);

        Task<MedicalBackground?> GetBackgroundAsync(Guid patientId);
        Task AddBackgroundAsync(MedicalBackground background);

        Task SaveChangesAsync();
    }

    // Asks the Appointment Service whether the current doctor (JWT forwarded)
    // has a non-cancelled appointment with the patient
    public interface IAppointmentServiceClient
    {
        Task<bool> HasRelationshipAsync(Guid patientUserId, CancellationToken ct = default);
    }
}
