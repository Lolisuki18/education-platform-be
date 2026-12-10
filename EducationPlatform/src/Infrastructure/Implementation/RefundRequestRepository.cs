using Domain.OrderManagement.Aggregate;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Implementation
{
    public class RefundRequestRepository : GenericRepository<RefundRequest>, IRefundRequestRepository
    {
        public RefundRequestRepository(EducationPlatformDBContext context) : base(context) { }

        public async Task<bool> ExistsForOrderAsync(Guid orderId, CancellationToken cancellationToken = default) =>
            await context.RefundRequests.AnyAsync(r => r.OrderID == orderId, cancellationToken);
    }
}
