using Application.Exceptions;
using Application.Features.Courses.ResubmitCourse;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Enum;
using FluentAssertions;
using Moq;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace UnitTests.Application.Features.Courses.ResubmitCourse
{
    public class ResubmitCourseCommandHandlerTests
    {
        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ICourseRepository> _courses = new();
        private readonly Mock<ICurrentUser> _currentUser = new();
        private readonly ResubmitCourseCommandHandler _handler;

        public ResubmitCourseCommandHandlerTests()
        {
            _unitOfWork.Setup(u => u.GetRepository<ICourseRepository>()).Returns(_courses.Object);
            _handler = new ResubmitCourseCommandHandler(_unitOfWork.Object, _currentUser.Object);
        }

        private static Course RejectedCourse(Guid teacherId)
        {
            var course = new Course(Guid.NewGuid(), "Title", "Description", 100m, "t.png", "slug", "p", "o", teacherId, Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);
            course.ReviewCourse(new List<Guid> { Guid.NewGuid() }, null, "no", Guid.NewGuid());
            return course;
        }

        [Fact]
        public async Task TheTeacher_PutsARejectedCourseBackInReview_AndItIsSaved()
        {
            var teacherId = Guid.NewGuid();
            var course = RejectedCourse(teacherId);
            _currentUser.Setup(u => u.Id).Returns(teacherId);
            _courses.Setup(r => r.GetByIdAsync(course.CourseID, It.IsAny<CancellationToken>())).ReturnsAsync(course);

            await _handler.Handle(new ResubmitCourseCommand { CourseID = course.CourseID }, CancellationToken.None);

            course.Status.Should().Be(CourseStatus.InReview);
            _unitOfWork.Verify(u => u.CommitAsync(teacherId.ToString()), Times.Once);
        }

        [Fact]
        public async Task ACourseOfAnotherTeacher_LooksLikeItDoesNotExist()
        {
            var course = RejectedCourse(Guid.NewGuid());
            _currentUser.Setup(u => u.Id).Returns(Guid.NewGuid());
            _courses.Setup(r => r.GetByIdAsync(course.CourseID, It.IsAny<CancellationToken>())).ReturnsAsync(course);

            var act = () => _handler.Handle(new ResubmitCourseCommand { CourseID = course.CourseID }, CancellationToken.None);

            await act.Should().ThrowAsync<NotFoundException>();
            course.Status.Should().Be(CourseStatus.Rejected);
        }

        [Fact]
        public async Task AMissingCourse_IsNotFound()
        {
            _currentUser.Setup(u => u.Id).Returns(Guid.NewGuid());

            var act = () => _handler.Handle(new ResubmitCourseCommand { CourseID = Guid.NewGuid() }, CancellationToken.None);

            await act.Should().ThrowAsync<NotFoundException>();
        }

        [Fact]
        public async Task WithoutASignedInUser_ItIsRefused()
        {
            _currentUser.Setup(u => u.Id).Returns((Guid?)null);

            var act = () => _handler.Handle(new ResubmitCourseCommand { CourseID = Guid.NewGuid() }, CancellationToken.None);

            await act.Should().ThrowAsync<AuthenticateException>();
        }
    }
}
