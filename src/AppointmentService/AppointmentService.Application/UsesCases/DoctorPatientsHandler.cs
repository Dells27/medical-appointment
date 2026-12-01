using AppointmentService.Application.DTOs;
using AppointmentService.Application.Interfaces;
using AppointmentService.Application.UseCases.CreateAppointment;
using AppointmentService.Domain.Entities;

namespace AppointmentService.Application.UsesCases.DoctorPatients;

// The doctor's view of their patients, built from their appointments
public class DoctorPatientsHandler
{
    private readonly IAppointmentRepository _repository;

    public DoctorPatientsHandler(IAppointmentRepository repository)
    {
        _repository = repository;
    }

    // One page of patients (ordered by name). The page's ids come from SQL; the summary
    // of each patient is then built from only those patients' appointments.
    public async Task<PagedResult<DoctorPatientResponse>> GetMyPatients(Guid doctorUserId, string? search, PageRequest page)
    {
        var ids = await _repository.GetDoctorPatientIdsPageAsync(doctorUserId, search, page);
        var appointments = await _repository.GetByDoctorAndPatientsAsync(doctorUserId, ids.items);
        var today = DateTime.Now.Date; // appointment dates are calendar dates (wall clock)

        var byPatient = appointments
            .Where(a => a.status != AppointmentStatus.Cancelled)
            .GroupBy(a => a.patientId)
            .Select(g =>
            {
                // Latest known name/email (older appointments may not have them)
                var latest = g.OrderByDescending(a => a.createdAt).First();
                var completed = g.Where(a => a.status == AppointmentStatus.Completed).ToList();
                var next = g
                    .Where(a => a.IsActive && a.appointmentDate.Date >= today)
                    .OrderBy(a => a.appointmentDate).ThenBy(a => a.appointmentTime)
                    .FirstOrDefault();

                return new DoctorPatientResponse
                {
                    patientId = g.Key,
                    patientName = g.Select(a => a.patientName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? latest.patientName,
                    patientEmail = g.Select(a => a.patientEmail).FirstOrDefault(e => !string.IsNullOrEmpty(e)) ?? latest.patientEmail,
                    completedVisits = completed.Count,
                    totalAppointments = g.Count(),
                    lastVisit = completed.Count > 0 ? completed.Max(a => a.appointmentDate) : null,
                    nextAppointmentDate = next?.appointmentDate,
                    nextAppointmentTime = next?.appointmentTime
                };
            })
            .ToDictionary(p => p.patientId);

        // Keep the SQL order (by name). A patient whose last appointment was cancelled
        // between the two queries is simply left out of this page.
        return new PagedResult<DoctorPatientResponse>
        {
            items = ids.items.Where(byPatient.ContainsKey).Select(id => byPatient[id]).ToList(),
            total = ids.total,
            page = ids.page,
            pageSize = ids.pageSize
        };
    }

    // The appointments between the doctor and one patient, newest first (403 if they never met)
    public async Task<PagedResult<AppointmentResponse>> GetAppointmentsWithPatient(Guid doctorUserId, Guid patientUserId, PageRequest page)
    {
        await EnsureRelationship(doctorUserId, patientUserId);
        var appointments = await _repository.GetByDoctorAndPatientPageAsync(doctorUserId, patientUserId, page);
        return appointments.Map(CreateAppointmentHandler.MapToResponse);
    }

    public Task<bool> HasRelationship(Guid doctorUserId, Guid patientUserId) =>
        _repository.HasRelationshipAsync(doctorUserId, patientUserId);

    private async Task EnsureRelationship(Guid doctorUserId, Guid patientUserId)
    {
        if (!await _repository.HasRelationshipAsync(doctorUserId, patientUserId))
            throw new UnauthorizedAccessException("This patient has no appointments with you");
    }
}
