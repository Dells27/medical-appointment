using MedicalRecordService.Application.DTOs;
using MedicalRecordService.Application.Interfaces;
using MedicalRecordService.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedicalRecordService.Infrastructure.Data;

public class MedicalRecordRepository : IMedicalRecordRepository
{
    private readonly MedicalRecordDbContext _context;

    public MedicalRecordRepository(MedicalRecordDbContext context)
    {
        _context = context;
    }

    public async Task<MedicalRecord?> GetByIdAsync(Guid id)
    {
        return await _context.MedicalRecords.FirstOrDefaultAsync(m => m.Id == id);
    }

    public async Task<MedicalRecord?> GetByAppointmentIdAsync(Guid appointmentId)
    {
        return await _context.MedicalRecords.FirstOrDefaultAsync(m => m.appointmentId == appointmentId);
    }

    public Task<PagedResult<MedicalRecord>> GetByPatientIdAsync(Guid patientId, PageRequest page) =>
        ToPageAsync(_context.MedicalRecords.Where(m => m.patientId == patientId), page);

    public Task<PagedResult<MedicalRecord>> GetByDoctorIdAsync(Guid doctorId, PageRequest page) =>
        ToPageAsync(_context.MedicalRecords.Where(m => m.doctorId == doctorId), page);

    // Consultations the doctor still has to document (shown in the page header)
    public Task<int> CountPendingNotesAsync(Guid doctorId) =>
        _context.MedicalRecords.CountAsync(m => m.doctorId == doctorId && !m.isCompleted);

    private static async Task<PagedResult<MedicalRecord>> ToPageAsync(IQueryable<MedicalRecord> query, PageRequest page)
    {
        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(m => m.appointmentDate)
            .ThenByDescending(m => m.createdAt)
            .ThenBy(m => m.Id) // stable order across pages
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync();
        return new PagedResult<MedicalRecord> { items = items, total = total, page = page.Page, pageSize = page.PageSize };
    }

    public async Task AddAsync(MedicalRecord record)
    {
        await _context.MedicalRecords.AddAsync(record);
    }

    public async Task<MedicalBackground?> GetBackgroundAsync(Guid patientId)
    {
        return await _context.MedicalBackgrounds.FirstOrDefaultAsync(b => b.patientId == patientId);
    }

    public async Task AddBackgroundAsync(MedicalBackground background)
    {
        await _context.MedicalBackgrounds.AddAsync(background);
    }

    public async Task SaveChangesAsync()
    {
        await _context.SaveChangesAsync();
    }
}
