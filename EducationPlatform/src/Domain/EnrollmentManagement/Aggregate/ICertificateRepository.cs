using Domain.Common.Interfaces;

namespace Domain.EnrollmentManagement.Aggregate
{
    public interface ICertificateRepository : IGenericRepository<Certificate>
    {
        Task<Certificate?> FindByEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken = default);
    }
}
