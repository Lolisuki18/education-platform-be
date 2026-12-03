using API.Models.Courses;
using Application.Features.Courses.ReviewCourse;
using Riok.Mapperly.Abstractions;

namespace API.Helpers
{
    /// <summary>Request DTO -> command mappings, generated at compile time.</summary>
    [Mapper]
    public static partial class RequestMapper
    {
        public static partial ReviewCourseCommand ToCommand(ReviewCourseRequestDto source);
    }
}
