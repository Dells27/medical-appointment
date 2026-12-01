using AppointmentService.Application.DTOs;
using AppointmentService.Application.Interfaces;
using AppointmentService.Application.UseCases.CreateAppointment;

namespace AppointmentService.Application.UsesCases.GetAppointment;

public class GetAppointmentService
{
    private readonly IAppointmentRepository _appointmentRepository;

    public GetAppointmentService (IAppointmentRepository appointmentRepository)
    {
        _appointmentRepository = appointmentRepository;
    }

    // Longest range the agenda may ask for in one request
    private const int MaxRangeDays = 62;

    public async Task<PagedResult<AppointmentResponse>> HandleByPatient(
        Guid patientId, string? scope, DateOnly? today, PageRequest page)
    {
        var result = await _appointmentRepository.GetPatientPageAsync(
            patientId, ParseScope(scope), ToDbDate(today), page);
        return result.Map(CreateAppointmentHandler.MapToResponse);
    }

    public async Task<PagedResult<AppointmentResponse>> HandleByDoctor(
        Guid doctorId, string? scope, DateOnly? today, string? search, PageRequest page)
    {
        var result = await _appointmentRepository.GetDoctorPageAsync(
            doctorId, ParseScope(scope), ToDbDate(today), search, page);
        return result.Map(CreateAppointmentHandler.MapToResponse);
    }

    // Tab badges: how many appointments each list has
    public Task<AppointmentCountsResponse> HandleCounts(Guid userId, bool isDoctor, DateOnly? today, string? search) =>
        _appointmentRepository.CountByScopeAsync(userId, isDoctor, ToDbDate(today), search);

    // Agenda week / dashboard "today": every appointment between two dates, not paginated
    public async Task<List<AppointmentResponse>> HandleDoctorRange(Guid doctorId, DateOnly from, DateOnly to)
    {
        if (to < from)
            throw new ArgumentException("'to' must be on or after 'from'");
        if (to.DayNumber - from.DayNumber > MaxRangeDays)
            throw new ArgumentException($"The range cannot be longer than {MaxRangeDays} days");

        var appointments = await _appointmentRepository.GetDoctorRangeAsync(doctorId, ToDbDate(from), ToDbDate(to));
        return appointments.Select(CreateAppointmentHandler.MapToResponse).ToList();
    }

    private static AppointmentListScope ParseScope(string? scope)
    {
        if (string.IsNullOrWhiteSpace(scope)) return AppointmentListScope.Upcoming;
        return Enum.TryParse<AppointmentListScope>(scope, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new ArgumentException($"Unknown scope '{scope}'. Use upcoming, pending, past, cancelled or history.");
    }

    // Appointment dates are stored as calendar dates at midnight UTC. The browser sends
    // its own "today" so the split between upcoming and past matches what the user sees.
    public static DateTime ToDbDate(DateOnly? date)
    {
        var d = date ?? DateOnly.FromDateTime(DateTime.Now);
        return new DateTime(d.Year, d.Month, d.Day, 0, 0, 0, DateTimeKind.Utc);
    }

    // Only the patient or the doctor of the appointment can read it
    public async Task<AppointmentResponse> HandleById(Guid id, Guid userId)
    {
        var appointment = await _appointmentRepository.GetByIdAsync (id)
            ?? throw new KeyNotFoundException("Appointment not found");

        if (!appointment.BelongsTo(userId))
            throw new UnauthorizedAccessException("You cannot access this appointment");

        return CreateAppointmentHandler.MapToResponse(appointment);
    }

}
