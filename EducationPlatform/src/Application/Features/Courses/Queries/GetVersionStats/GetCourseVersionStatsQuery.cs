using Application.Interface;
using Domain.CourseManagement.Enum;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Courses.Queries.GetVersionStats
{
    /// <summary>How course versions are doing across the platform: what waits for review, how long reviews take, who is on an old version.</summary>
    public class GetCourseVersionStatsQuery : IRequest<CourseVersionStatsDTO>
    {
    }

    public class CourseVersionStatsDTO
    {
        /// <summary>Number of versions per status (Draft, InReview, Rejected, Published, Superseded).</summary>
        public Dictionary<string, int> VersionsByStatus { get; set; } = new();

        /// <summary>Versions that are waiting for an administrator right now.</summary>
        public int WaitingForReview { get; set; }

        /// <summary>Versions reviewed so far: approved and sent back.</summary>
        public int Approved { get; set; }
        public int Rejected { get; set; }

        /// <summary>Share of reviews that sent the version back, 0-100 (0 when nothing was reviewed).</summary>
        public decimal RejectionRate { get; set; }

        /// <summary>Hours from submission to the administrator's decision, over the reviewed versions (null when there are none).</summary>
        public double? AverageReviewHours { get; set; }

        /// <summary>Enrollments by whether the student learns from the version on sale or from an older one.</summary>
        public int EnrollmentsOnLiveVersion { get; set; }
        public int EnrollmentsOnOlderVersion { get; set; }

        /// <summary>Of the courses that have a newer version, the share of enrollments still on an older one, 0-100.</summary>
        public decimal OlderVersionShare { get; set; }
    }

    public class GetCourseVersionStatsQueryHandler : IRequestHandler<GetCourseVersionStatsQuery, CourseVersionStatsDTO>
    {
        private readonly IApplicationDBContext _db;

        public GetCourseVersionStatsQueryHandler(IApplicationDBContext db)
        {
            _db = db;
        }

        public async Task<CourseVersionStatsDTO> Handle(GetCourseVersionStatsQuery request, CancellationToken cancellationToken)
        {
            var byStatus = await _db.CourseVersions.AsNoTracking()
                .GroupBy(v => v.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            // Only decisions an administrator made on a submitted version count: a course published without one (a seed, an import),
            // or taken down by a complaint, is not a review
            var decisions = await _db.CourseVersions.AsNoTracking()
                .Where(v => v.ReviewedAt != null)
                .Select(v => new { v.SubmittedAt, v.ReviewedAt, v.ReviewApproved })
                .ToListAsync(cancellationToken);

            var approved = decisions.Count(d => d.ReviewApproved == true);
            var rejected = decisions.Count - approved;
            var hours = decisions
                .Where(d => d.SubmittedAt != null)
                .Select(d => (d.ReviewedAt!.Value - d.SubmittedAt!.Value).TotalHours)
                .Where(h => h >= 0)
                .ToList();

            // Enrollments of courses that are on sale: on the version being sold or on an older one
            var enrollments = await _db.Enrollments.AsNoTracking()
                .Where(e => _db.CourseVersions.Any(v => v.CourseID == e.CourseID && v.Status == CourseVersionStatus.Published))
                .Select(e => _db.CourseVersions.Any(v => v.CourseVersionID == e.CourseVersionID && v.Status == CourseVersionStatus.Published))
                .ToListAsync(cancellationToken);
            var onLive = enrollments.Count(isLive => isLive);
            var onOlder = enrollments.Count - onLive;

            return new CourseVersionStatsDTO
            {
                VersionsByStatus = byStatus.ToDictionary(x => x.Status.ToString(), x => x.Count),
                WaitingForReview = byStatus.Where(x => x.Status == CourseVersionStatus.InReview).Sum(x => x.Count),
                Approved = approved,
                Rejected = rejected,
                RejectionRate = decisions.Count == 0 ? 0 : Math.Round((decimal)rejected * 100 / decisions.Count, 2),
                AverageReviewHours = hours.Count == 0 ? null : Math.Round(hours.Average(), 2),
                EnrollmentsOnLiveVersion = onLive,
                EnrollmentsOnOlderVersion = onOlder,
                OlderVersionShare = enrollments.Count == 0 ? 0 : Math.Round((decimal)onOlder * 100 / enrollments.Count, 2)
            };
        }
    }
}
