using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PatientService.Application.DTOs;
using PatientService.Application.Interfaces;
using PatientService.Infrastructure.Data;
using PatientService.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace PatientService.Infrastructure.Data
{
    public class PatientRepository : IPatientRepository
    {

        private readonly PatientDbContext _context;
      public PatientRepository(PatientDbContext context) { 
        _context = context;
       
        }


        public async Task<Patient?> GetByIdAsync(Guid id)
        {
            return await _context.Patients
                .Include(p => p.Document)
                .FirstOrDefaultAsync(p => p.id == id);
        }

        public async Task<Patient?> GetByUserIdAsync(Guid userId)
        {
            return await _context.Patients
                .Include(p => p.Document)
                .FirstOrDefaultAsync (p => p.userId == userId);
        }

        public async Task<Guid?> GetIdByUserIdAsync(Guid userId)
        {
            return await _context.Patients
                .Where(p => p.userId == userId)
                .Select(p => (Guid?)p.id)
                .FirstOrDefaultAsync();
        }

        public async Task<PagedResult<MedicalDocument>> GetDocumentsPageAsync(Guid patientId, string? uploadedByRole, PageRequest page)
        {
            var query = _context.MedicalDocuments.Where(d => d.patientId == patientId);
            if (uploadedByRole is not null)
                query = query.Where(d => d.uploadedByRole == uploadedByRole);
            var total = await query.CountAsync();
            var items = await query
                .OrderByDescending(d => d.uploadedAt)
                .ThenBy(d => d.id) // stable order across pages
                .Skip(page.Skip)
                .Take(page.PageSize)
                .ToListAsync();

            return new PagedResult<MedicalDocument> { items = items, total = total, page = page.Page, pageSize = page.PageSize };
        }

        public async Task<bool> ExistsAsync(Guid userId)
        {
            return await _context.Patients.AnyAsync(p => p.userId == userId);
        }

        public async Task AddAsync (Patient entity)
        {
            await _context.Patients.AddAsync(entity);
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }

    }
}
