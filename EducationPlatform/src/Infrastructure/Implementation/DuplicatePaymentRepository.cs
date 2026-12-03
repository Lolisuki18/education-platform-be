using Domain.OrderManagement.Aggregate;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Implementation
{
    public class DuplicatePaymentRepository : GenericRepository<DuplicatePayment>, IDuplicatePaymentRepository
    {
        public DuplicatePaymentRepository(EducationPlatformDBContext context) : base(context) { }

        public async Task<bool> ExistsForOrderAsync(Guid orderId, CancellationToken cancellationToken = default) =>
            await context.DuplicatePayments.AnyAsync(d => d.OrderID == orderId, cancellationToken);
    }
}
