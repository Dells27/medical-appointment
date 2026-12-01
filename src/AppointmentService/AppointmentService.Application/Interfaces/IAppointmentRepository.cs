using AppointmentService.Application.DTOs;
using AppointmentService.Domain.Entities;

namespace AppointmentService.Application.Interfaces
{
    public interface IAppointmentRepository
    {
        Task<Appointment?> GetByIdAsync(Guid id);
        Task<List<Appointment>> GetByDoctorIdAsync(Guid doctorId);
        Task<List<Appointment>> GetByDoctorAndDateAsync(Guid doctorId, DateTime date);

        // Paginated lists — filtering, ordering and paging happen in SQL.
        // "today" is a calendar date (midnight UTC, like appointmentDate).
        Task<PagedResult<Appointment>> GetPatientPageAsync(Guid patientId, AppointmentListScope scope, DateTime today, PageRequest page);
        Task<PagedResult<Appointment>> GetDoctorPageAsync(Guid doctorId, AppointmentListScope scope, DateTime today, string? search, PageRequest page);
        Task<AppointmentCountsResponse> CountByScopeAsync(Guid userId, bool isDoctor, DateTime today, string? search);
        Task<List<Appointment>> GetDoctorRangeAsync(Guid doctorId, DateTime from, DateTime to);
        Task<PagedResult<Appointment>> GetByDoctorAndPatientPageAsync(Guid doctorId, Guid patientId, PageRequest page);

        // The doctor's patients (non-cancelled appointments), one page of ids ordered by name
        Task<PagedResult<Guid>> GetDoctorPatientIdsPageAsync(Guid doctorId, string? search, PageRequest page);
        Task<List<Appointment>> GetByDoctorAndPatientsAsync(Guid doctorId, IReadOnlyCollection<Guid> patientIds);
        Task<bool> IsSlotTakenAsync(Guid doctorId, DateTime date, TimeOnly time, Guid? excludeAppointmentId = null);
        Task<bool> HasRelationshipAsync(Guid doctorId, Guid patientId);
        Task AddAsync(Appointment appointment);
        Task SaveChangesAsync();
    }
}
