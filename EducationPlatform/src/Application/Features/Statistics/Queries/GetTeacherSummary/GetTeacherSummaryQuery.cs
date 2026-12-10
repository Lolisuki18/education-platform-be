using Mediation;
using Application.Interface;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Application.Exceptions;

namespace Application.Features.Statistics.Queries.GetTeacherSummary
{
    public class TeacherSummaryDTO
    {
        public int TotalCourses { get; set; }
        public int ActiveStudents { get; set; }
        public double AverageRating { get; set; }
        public decimal TotalRevenue { get; set; }

        /// <summary>Orders of the teacher's courses that were refunded, and the teacher's share of them (not in <see cref="TotalRevenue"/>).</summary>
        public int RefundedOrders { get; set; }
        public decimal RefundedAmount { get; set; }
        public Dictionary<string, int> CourseStatusDistribution { get; set; } = new();
        public List<MonthlyRevenuePointDTO> MonthlyRevenue { get; set; } = new();
    }

    public class MonthlyRevenuePointDTO
    {
        public string Month { get; set; } = default!;
        public decimal Revenue { get; set; }
    }

    public class GetTeacherSummaryQuery : IRequest<TeacherSummaryDTO>, Application.Common.Behaviors.ICachedQuery
    {
    }

    public class GetTeacherSummaryQueryHandler : IRequestHandler<GetTeacherSummaryQuery, TeacherSummaryDTO>
    {
        private readonly IApplicationDBContext _context;
        private readonly ICurrentUser _currentUser;

        public GetTeacherSummaryQueryHandler(IApplicationDBContext context, ICurrentUser currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<TeacherSummaryDTO> Handle(GetTeacherSummaryQuery request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var teacherId = _currentUser.Id.Value;

            // 1. Total Courses
            var totalCourses = await _context.Courses
                .AsNoTracking()
                .CountAsync(c => c.TeacherID == teacherId, cancellationToken);

            // 2. Active Students: people, not enrollments (one student in three of the teacher's courses counts once)
            var activeStudents = await _context.Enrollments
                .AsNoTracking()
                .Where(e => e.Course.TeacherID == teacherId)
                .Select(e => e.StudentID)
                .Distinct()
                .CountAsync(cancellationToken);

            // 3. Average Rating (from CourseReviews where the course belongs to the teacher)
            // The database averages; a nullable cast makes "no reviews" come back as null instead of an error
            var averageOrNull = await _context.CourseReviews
                .AsNoTracking()
                .Where(r => r.Course.TeacherID == teacherId && r.DeleteAt == null)
                .AverageAsync(r => (double?)r.Rating, cancellationToken);

            double averageRating = averageOrNull.HasValue ? Math.Round(averageOrNull.Value, 1) : 0.0;

            // 4. Total Revenue (teacher's share from paid orders of their courses)
            var totalRevenue = await _context.Orders
                .AsNoTracking()
                .Where(o => o.Course.TeacherID == teacherId && o.PaidAt != null && o.Status != Domain.OrderManagement.Enum.OrderStatus.Refunded)
                .SumAsync(o => o.TeacherAmount, cancellationToken);

            // 4b. Refunds: money that went back to students, so the teacher can see why revenue is lower than sales
            var refunded = await _context.Orders
                .AsNoTracking()
                .Where(o => o.Course.TeacherID == teacherId && o.Status == Domain.OrderManagement.Enum.OrderStatus.Refunded)
                .GroupBy(o => 1)
                .Select(g => new { Count = g.Count(), Amount = g.Sum(o => o.TeacherAmount) })
                .FirstOrDefaultAsync(cancellationToken);

            // 5. Course Status Distribution
            var courseStatusGroup = await _context.Courses
                .AsNoTracking()
                .Where(c => c.TeacherID == teacherId)
                .GroupBy(c => c.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            var distribution = new Dictionary<string, int>
            {
                { "InReview", 0 },
                { "Published", 0 },
                { "Rejected", 0 }
            };

            foreach (var item in courseStatusGroup)
            {
                var statusStr = item.Status.ToString();
                if (distribution.ContainsKey(statusStr))
                {
                    distribution[statusStr] = item.Count;
                }
            }

            // 6. Monthly Revenue (for the last 6 months)
            var sixMonthsAgo = DateTime.UtcNow.AddMonths(-6);
            var revenueByMonth = await _context.Orders
                .AsNoTracking()
                .Where(o => o.Course.TeacherID == teacherId && o.PaidAt != null && o.Status != Domain.OrderManagement.Enum.OrderStatus.Refunded && o.PaidAt >= sixMonthsAgo)
                .GroupBy(o => new { o.PaidAt!.Value.Year, o.PaidAt!.Value.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Revenue = g.Sum(o => o.TeacherAmount) })
                .ToListAsync(cancellationToken);

            var monthlyRevenueList = new List<MonthlyRevenuePointDTO>();
            for (int i = 5; i >= 0; i--)
            {
                var monthDate = DateTime.UtcNow.AddMonths(-i);
                var monthLabel = monthDate.ToString("yyyy-MM");

                var monthRevenue = revenueByMonth
                    .Where(o => o.Year == monthDate.Year && o.Month == monthDate.Month)
                    .Sum(o => o.Revenue);

                monthlyRevenueList.Add(new MonthlyRevenuePointDTO
                {
                    Month = monthLabel,
                    Revenue = monthRevenue
                });
            }

            return new TeacherSummaryDTO
            {
                TotalCourses = totalCourses,
                ActiveStudents = activeStudents,
                AverageRating = averageRating,
                TotalRevenue = totalRevenue,
                RefundedOrders = refunded?.Count ?? 0,
                RefundedAmount = refunded?.Amount ?? 0,
                CourseStatusDistribution = distribution,
                MonthlyRevenue = monthlyRevenueList
            };
        }
    }
}
