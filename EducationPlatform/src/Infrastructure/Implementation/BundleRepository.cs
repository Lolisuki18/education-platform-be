using Domain.OrderManagement.Aggregate;
using Infrastructure.Persistence;

namespace Infrastructure.Implementation
{
    public class BundleRepository : GenericRepository<Bundle>, IBundleRepository
    {
        public BundleRepository(EducationPlatformDBContext context) : base(context) { }
    }
}
