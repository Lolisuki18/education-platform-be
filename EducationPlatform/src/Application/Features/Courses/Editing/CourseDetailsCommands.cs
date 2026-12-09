using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.Editing
{
    public class UpdateCourseDetailsCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string ThumbnailName { get; set; } = string.Empty;
        public string Prerequisites { get; set; } = string.Empty;
        public string LearningOutcomes { get; set; } = string.Empty;
        public Guid GradeID { get; set; }
        public Guid SubjectID { get; set; }
    }

    public class UpdateCourseDetailsCommandHandler : CourseEditHandler<UpdateCourseDetailsCommand, Unit>
    {
        public UpdateCourseDetailsCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, UpdateCourseDetailsCommand c)
        {
            course.UpdateDetails(c.Title, c.Description, c.ThumbnailName, c.Prerequisites, c.LearningOutcomes, c.GradeID, c.SubjectID);
            return Unit.Value;
        }
    }

    public class ChangeCoursePriceCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }

        /// <summary>Null makes the course free.</summary>
        public decimal? Price { get; set; }
    }

    public class ChangeCoursePriceCommandHandler : CourseEditHandler<ChangeCoursePriceCommand, Unit>
    {
        public ChangeCoursePriceCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, ChangeCoursePriceCommand c)
        {
            course.ChangePrice(c.Price);
            return Unit.Value;
        }
    }
}
