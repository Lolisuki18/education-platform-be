using Application.Results;
using Mediation;

namespace Application.Features.Courses.Queries.GetCourseDetail
{
    public class GetCourseDetailQuery : IRequest<CourseDetailDTO>
    {
        public Guid CourseID { get; set; }

        /// <summary>Only the teacher of the course and administrators can ask for a version other than the default one.</summary>
        public Guid? VersionID { get; set; }
    }
}
