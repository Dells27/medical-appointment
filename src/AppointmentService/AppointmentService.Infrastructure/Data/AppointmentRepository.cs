using AppointmentService.Domain.Entities;
using AppointmentService.Application.DTOs;
using AppointmentService.Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AppointmentService.Infrastructure.Data.Repositories;

public class AppointmentRepository: IAppointmentRepository
{
    private readonly AppointmentDbContext _context;

    public AppointmentRepository(AppointmentDbContext dbContext)
    {
        _context = dbContext;
    }

    public async Task<Appointment?> GetByIdAsync(Guid id)
    {
        return await _context.Appointments.FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<List<Appointment>> GetByDoctorIdAsync (Guid doctorId)
    {
        return await _context.Appointments
            .Where(x => x.doctorId == doctorId)
            .OrderByDescending(x => x.appointmentDate)
            .ThenByDescending(x => x.appointmentTime)
            .ToListAsync();
    }

    public async Task<List<Appointment>> GetByDoctorAndDateAsync (Guid doctorId, DateTime date)
    {
        return await _context.Appointments
            .Where(x => x.doctorId == doctorId
                && x.appointmentDate == date
                && x.status != AppointmentStatus.Cancelled)
            .ToListAsync();
    }

    // ============================================================
    // Paginated lists
    // ============================================================

    public Task<PagedResult<Appointment>> GetPatientPageAsync(Guid patientId, AppointmentListScope scope, DateTime today, PageRequest page)
    {
        var query = _context.Appointments.Where(a => a.patientId == patientId);
        return ToPageAsync(Order(InScope(query, scope, today), scope), page);
    }

    public Task<PagedResult<Appointment>> GetDoctorPageAsync(Guid doctorId, AppointmentListScope scope, DateTime today, string? search, PageRequest page)
    {
        var query = SearchByPatient(_context.Appointments.Where(a => a.doctorId == doctorId), search);
        return ToPageAsync(Order(InScope(query, scope, today), scope), page);
    }

    // One small COUNT per tab (all served by the (doctor|patient, date) indexes)
    public async Task<AppointmentCountsResponse> CountByScopeAsync(Guid userId, bool isDoctor, DateTime today, string? search)
    {
        var mine = isDoctor
            ? SearchByPatient(_context.Appointments.Where(a => a.doctorId == userId), search)
            : _context.Appointments.Where(a => a.patientId == userId);

        var counts = new AppointmentCountsResponse
        {
            upcoming = await InScope(mine, AppointmentListScope.Upcoming, today).CountAsync(),
            pending = await InScope(mine, AppointmentListScope.Pending, today).CountAsync(),
            past = await InScope(mine, AppointmentListScope.Past, today).CountAsync(),
            cancelled = await InScope(mine, AppointmentListScope.Cancelled, today).CountAsync()
        };
        counts.history = counts.past + counts.cancelled;
        return counts;
    }

    // Every appointment in [from, to] (calendar dates), for the agenda week and "today"
    public async Task<List<Appointment>> GetDoctorRangeAsync(Guid doctorId, DateTime from, DateTime to)
    {
        return await _context.Appointments
            .Where(a => a.doctorId == doctorId && a.appointmentDate >= from && a.appointmentDate <= to)
            .OrderBy(a => a.appointmentDate)
            .ThenBy(a => a.appointmentTime)
            .ToListAsync();
    }

    public Task<PagedResult<Appointment>> GetByDoctorAndPatientPageAsync(Guid doctorId, Guid patientId, PageRequest page)
    {
        var query = _context.Appointments
            .Where(a => a.doctorId == doctorId && a.patientId == patientId)
            .OrderByDescending(a => a.appointmentDate)
            .ThenByDescending(a => a.appointmentTime);
        return ToPageAsync(query, page);
    }

    public async Task<PagedResult<Guid>> GetDoctorPatientIdsPageAsync(Guid doctorId, string? search, PageRequest page)
    {
        var patients = _context.Appointments
            .Where(a => a.doctorId == doctorId && a.status != AppointmentStatus.Cancelled)
            .GroupBy(a => a.patientId)
            .Select(g => new
            {
                PatientId = g.Key,
                // max() skips NULLs, so this is the known name/email (older rows may lack them)
                Name = g.Max(a => a.patientName),
                Email = g.Max(a => a.patientEmail)
            });

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = LikePattern(search);
            patients = patients.Where(p =>
                EF.Functions.ILike(p.Name ?? "", pattern, "\\") ||
                EF.Functions.ILike(p.Email ?? "", pattern, "\\"));
        }

        var total = await patients.CountAsync();
        var ids = await patients
            .OrderBy(p => p.Name)
            .ThenBy(p => p.PatientId)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(p => p.PatientId)
            .ToListAsync();

        return new PagedResult<Guid> { items = ids, total = total, page = page.Page, pageSize = page.PageSize };
    }

    public async Task<List<Appointment>> GetByDoctorAndPatientsAsync(Guid doctorId, IReadOnlyCollection<Guid> patientIds)
    {
        return await _context.Appointments
            .Where(a => a.doctorId == doctorId && patientIds.Contains(a.patientId))
            .ToListAsync();
    }

    // Same rules the UI tabs used to apply in the browser (see AppointmentListScope)
    private static IQueryable<Appointment> InScope(IQueryable<Appointment> query, AppointmentListScope scope, DateTime today) => scope switch
    {
        AppointmentListScope.Upcoming => query.Where(a =>
            (a.status == AppointmentStatus.Scheduled || a.status == AppointmentStatus.Confirmed) && a.appointmentDate >= today),
        AppointmentListScope.Pending => query.Where(a =>
            a.status == AppointmentStatus.Scheduled && a.appointmentDate >= today),
        AppointmentListScope.Past => query.Where(a =>
            a.status == AppointmentStatus.Completed || a.status == AppointmentStatus.NoShow ||
            ((a.status == AppointmentStatus.Scheduled || a.status == AppointmentStatus.Confirmed) && a.appointmentDate < today)),
        AppointmentListScope.Cancelled => query.Where(a => a.status == AppointmentStatus.Cancelled),
        AppointmentListScope.History => query.Where(a =>
            !((a.status == AppointmentStatus.Scheduled || a.status == AppointmentStatus.Confirmed) && a.appointmentDate >= today)),
        _ => throw new ArgumentOutOfRangeException(nameof(scope))
    };

    // Upcoming lists read soonest first; history lists newest first
    private static IQueryable<Appointment> Order(IQueryable<Appointment> query, AppointmentListScope scope) =>
        scope is AppointmentListScope.Upcoming or AppointmentListScope.Pending
            ? query.OrderBy(a => a.appointmentDate).ThenBy(a => a.appointmentTime).ThenBy(a => a.Id)
            : query.OrderByDescending(a => a.appointmentDate).ThenByDescending(a => a.appointmentTime).ThenBy(a => a.Id);

    private static IQueryable<Appointment> SearchByPatient(IQueryable<Appointment> query, string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return query;
        var pattern = LikePattern(search);
        return query.Where(a => EF.Functions.ILike(a.patientName ?? "", pattern, "\\"));
    }

    // "ana_m%" must match literally, so escape LIKE wildcards before wrapping in %...%
    private static string LikePattern(string search) =>
        "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    private static async Task<PagedResult<Appointment>> ToPageAsync(IQueryable<Appointment> ordered, PageRequest page)
    {
        var total = await ordered.CountAsync();
        var items = await ordered.Skip(page.Skip).Take(page.PageSize).ToListAsync();
        return new PagedResult<Appointment> { items = items, total = total, page = page.Page, pageSize = page.PageSize };
    }

    // Cancelled appointments free the slot (matches the filtered unique index)
    public async Task<bool> IsSlotTakenAsync(Guid doctorId, DateTime date, TimeOnly time, Guid? excludeAppointmentId = null)
    {
        return await _context.Appointments.AnyAsync(
            x => x.doctorId == doctorId
            && x.appointmentDate == date
            && x.appointmentTime == time
            && x.status != AppointmentStatus.Cancelled
            && (excludeAppointmentId == null || x.Id != excludeAppointmentId));
    }

    // A doctor may access a patient's clinical data only if they share a non-cancelled appointment
    public async Task<bool> HasRelationshipAsync(Guid doctorId, Guid patientId)
    {
        return await _context.Appointments.AnyAsync(
            x => x.doctorId == doctorId
            && x.patientId == patientId
            && x.status != AppointmentStatus.Cancelled);
    }

    public async Task AddAsync (Appointment appointment)
    {
         await _context.AddAsync(appointment);
    }


    public async Task SaveChangesAsync()
    {
        await _context.SaveChangesAsync();
    }
}
