using Domain.Common.Interfaces;
using Domain.Exceptions;

namespace Domain.OrderManagement.Aggregate
{
    /// <summary>
    /// Several courses of one teacher sold together for one price. Buying it creates one order per course, all paid with the
    /// same PayOS order code, so revenue and enrollments stay per course.
    /// </summary>
    public class Bundle
    {
        public const int MinCourses = 2;
        public const int MaxCourses = 10;

        public Guid BundleID { get; private set; }
        public Guid TeacherID { get; private set; }
        public string Title { get; private set; } = string.Empty;
        public decimal Price { get; private set; }
        public List<Guid> CourseIds { get; private set; } = new();
        public bool IsActive { get; private set; }
        public DateTime CreatedAt { get; private set; }

        // EF Core calls this constructor and then fills the properties
        protected Bundle() { }

        public Bundle(Guid teacherId, string title, decimal price, IEnumerable<Guid> courseIds)
        {
            var ids = courseIds?.Distinct().ToList() ?? new List<Guid>();
            if (teacherId == Guid.Empty)
                throw new DomainException("A bundle needs a teacher");
            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Bundle title is required");
            if (price <= 0 || price != Math.Truncate(price))
                throw new DomainException("Bundle price must be a positive whole amount");
            if (ids.Count < MinCourses || ids.Count > MaxCourses)
                throw new DomainException($"A bundle has {MinCourses} to {MaxCourses} courses");

            BundleID = Guid.NewGuid();
            TeacherID = teacherId;
            Title = title.Trim();
            Price = price;
            CourseIds = ids;
            IsActive = true;
            CreatedAt = DateTime.UtcNow;
        }

        public void SetActive(bool active) => IsActive = active;

        /// <summary>
        /// Splits what is paid over the courses in proportion to their prices, in whole dong; the last course takes what
        /// rounding leaves over, so the parts always add up to <paramref name="total"/>.
        /// </summary>
        public static List<decimal> Split(decimal total, IReadOnlyList<decimal> prices)
        {
            var sum = prices.Sum();
            var shares = prices.Take(prices.Count - 1).Select(p => Math.Floor(total * p / sum)).ToList();
            shares.Add(total - shares.Sum());
            return shares;
        }
    }

    public interface IBundleRepository : IGenericRepository<Bundle>
    {
    }
}
