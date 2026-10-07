using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.Common.Interfaces;

namespace Domain.CourseManagement.Aggregate
{
    public interface IComplaintRepository : IGenericRepository<Complaint>
    {
        Task<Complaint?> GetComplaintDetailByID(Guid complaintId, CancellationToken cancellationToken = default);

        Task<IEnumerable<Complaint>> GetComplaintsAsync(
            ComplaintStatus? complaintStatus,
            Guid? teacherId,
            int pageIndex = 1,
            int pageSize = 10,
            CancellationToken cancellationToken = default);

        /// <summary>How many complaints match the same filters as <see cref="GetComplaintsAsync"/>.</summary>
        Task<int> CountComplaintsAsync(
            ComplaintStatus? complaintStatus,
            Guid? teacherId,
            CancellationToken cancellationToken = default);

        Task<IEnumerable<Complaint>> GetApprovedByCoursesAsync(Guid courseId, CancellationToken cancellationToken = default);

        void CreateComplaint(Complaint complaint);

        void UpdateComplaint(Complaint complaint);

        void RemoveComplaints(IEnumerable<Complaint> complaints);
    }
}
