using Application.Mapping;
using Application.Results;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Domain.IdentityManagement.Aggregate;
using Domain.IdentityManagement.Enum;
using FluentAssertions;
using Xunit;

namespace UnitTests.Application.Mapping
{
    public class GeneratedMapperTests
    {
        private readonly IMapper _mapper = new GeneratedMapper();

        private static Course NewCourse(decimal? price = 250_000m)
        {
            var grade = new Grade(Guid.NewGuid(), "Grade 10");
            var subject = new Subject(Guid.NewGuid(), "PHY10", "Physics 10", grade.GradeID);
            var teacher = new User(Guid.NewGuid(), "t@example.com", "Secret123", "0900000000", "Teacher", null, Role.Teacher, DateTime.UtcNow, true);

            var course = new Course(
                Guid.NewGuid(), "Physics", "Description", price, "thumb.png", "physics", "None", "Outcomes",
                teacher.UserID, grade.GradeID, subject.SubjectID, DateTime.UtcNow);

            // Navigations are loaded by the query (Include); a bare entity has none, and the mapper refuses to guess
            Set(course, nameof(Course.Teacher), teacher);
            Set(course, nameof(Course.Grade), grade);
            Set(course, nameof(Course.Subject), subject);
            return course;
        }

        private static void Set(object target, string property, object value)
        {
            target.GetType().GetProperty(property)!.SetValue(target, value);
        }

        [Fact]
        public void ACourse_IsMappedWithItsPriceAmount_AndStatusAsText()
        {
            var course = NewCourse(250_000m);

            var dto = _mapper.Map<CourseDTO>(course);

            dto.CourseID.Should().Be(course.CourseID);
            dto.Title.Should().Be("Physics");
            dto.Price.Should().Be(250_000m);
            dto.Status.Should().Be(course.Status.ToString());
        }

        [Fact]
        public void AFreeCourse_HasAZeroPrice()
        {
            _mapper.Map<CourseDTO>(NewCourse(null)).Price.Should().Be(0m);
        }

        [Fact]
        public void ACourseCanAlsoBeMappedToItsDetailView()
        {
            var course = NewCourse();

            var dto = _mapper.Map<CourseDetailDTO>(course);

            dto.CourseID.Should().Be(course.CourseID);
            dto.Price.Should().Be(250_000m);
        }

        [Fact]
        public void AList_IsMappedElementByElement_IntoWhicheverCollectionTypeIsAsked()
        {
            var grades = new[] { new Grade(Guid.NewGuid(), "Grade 10"), new Grade(Guid.NewGuid(), "Grade 11") };

            var asEnumerable = _mapper.Map<IEnumerable<GradeDTO>>(grades);
            var asList = _mapper.Map<List<GradeDTO>>(grades);

            asEnumerable.Select(g => g.Name).Should().Equal("Grade 10", "Grade 11");
            asList.Should().HaveCount(2);
        }

        [Fact]
        public void AnEmptyList_MapsToAnEmptyList()
        {
            _mapper.Map<IEnumerable<GradeDTO>>(Array.Empty<Grade>()).Should().BeEmpty();
        }

        [Fact]
        public void AUserDto_NeverCarriesTheCredentials()
        {
            var user = new User(Guid.NewGuid(), "a@example.com", "Secret123", "0901111111", "Alice", null, Role.Student, DateTime.UtcNow, true);

            var dto = _mapper.Map<UserDTO>(user);

            dto.Email.Should().Be("a@example.com");
            typeof(UserDTO).GetProperties().Select(p => p.Name).Should().NotContain(new[] { "Password", "EmailOtp", "PasswordResetOtp" });
        }

        [Fact]
        public void APairWithoutAMapping_FailsLoudly_InsteadOfReturningAnEmptyObject()
        {
            var act = () => _mapper.Map<GradeDTO>(new Subject(Guid.NewGuid(), "M", "Math", Guid.NewGuid()));

            act.Should().Throw<InvalidOperationException>().WithMessage("*No mapping*");
        }

        [Fact]
        public void ANullSource_IsRejected()
        {
            var act = () => _mapper.Map<GradeDTO>(null!);

            act.Should().Throw<ArgumentNullException>();
        }

        [Theory]
        [InlineData(0, 0, 0)]
        [InlineData(3, 0, 0)]
        [InlineData(3, 1, 33.33)]
        [InlineData(4, 4, 100)]
        public void AChapterProgress_ReportsTheShareOfCompletedLessons(int lessons, int completed, double expected)
        {
            var progress = new ChapterProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            for (var i = 0; i < lessons; i++)
            {
                var lesson = progress.AddLessonProgress(Guid.NewGuid());
                if (i < completed) lesson.MarkCompleted();
            }

            var dto = ApplicationMapper.ToDto(progress)!;

            dto.CompletionRate.Should().Be((decimal)expected);
        }
    }
}
