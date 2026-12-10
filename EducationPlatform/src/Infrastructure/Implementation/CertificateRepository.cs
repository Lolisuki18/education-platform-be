using Domain.EnrollmentManagement.Aggregate;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Implementation
{
    public class CertificateRepository : GenericRepository<Certificate>, ICertificateRepository
    {
        public CertificateRepository(EducationPlatformDBContext context) : base(context) { }

        public Task<Certificate?> FindByEnrollmentAsync(Guid enrollmentId, CancellationToken cancellationToken = default) =>
            context.Certificates.FirstOrDefaultAsync(c => c.EnrollmentID == enrollmentId, cancellationToken);
    }
}
