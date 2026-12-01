using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PatientService.Application.DTOs;
using PatientService.Domain.Entities;

namespace PatientService.Application.Interfaces
{
    public interface IPatientRepository
    {
         Task<Patient?> GetByIdAsync(Guid id);
         Task<Patient?> GetByUserIdAsync(Guid userId);
         Task<bool> ExistsAsync(Guid userDd);

        // Documents are read page by page (newest first) instead of loading the whole aggregate
        Task<Guid?> GetIdByUserIdAsync(Guid userId);
        Task<PagedResult<MedicalDocument>> GetDocumentsPageAsync(Guid patientId, string? uploadedByRole, PageRequest page);
        Task AddAsync(Patient entity);
        Task SaveChangesAsync();
    }
}
