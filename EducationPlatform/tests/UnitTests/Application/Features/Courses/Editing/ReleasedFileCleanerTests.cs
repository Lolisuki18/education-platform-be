using Application.Features.Courses.Editing;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System;
using System.Threading.Tasks;
using Xunit;

namespace UnitTests.Application.Features.Courses.Editing
{
    public class ReleasedFileCleanerTests
    {
        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<ICourseRepository> _courses = new();
        private readonly Mock<IStorageService> _storage = new();
        private readonly ReleasedFileCleaner _cleaner;

        public ReleasedFileCleanerTests()
        {
            _unitOfWork.Setup(u => u.GetRepository<ICourseRepository>()).Returns(_courses.Object);
            _cleaner = new ReleasedFileCleaner(_unitOfWork.Object, _storage.Object, NullLogger<ReleasedFileCleaner>.Instance);
        }

        [Fact]
        public async Task AFileNothingUses_IsDeleted_OnceEvenIfListedTwice()
        {
            _courses.Setup(c => c.IsFileInUse("a.mp4", default)).ReturnsAsync(false);

            await _cleaner.DeleteUnusedAsync(new[] { "a.mp4", "a.mp4" });

            _storage.Verify(s => s.DeleteAsync("a.mp4"), Times.Once);
        }

        [Fact]
        public async Task AFileAnotherVersionUses_IsKept()
        {
            _courses.Setup(c => c.IsFileInUse("shared.mp4", default)).ReturnsAsync(true);

            await _cleaner.DeleteUnusedAsync(new[] { "shared.mp4" });

            _storage.Verify(s => s.DeleteAsync(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task BlankLinks_AreIgnored()
        {
            await _cleaner.DeleteUnusedAsync(new[] { "", "  " });

            _courses.Verify(c => c.IsFileInUse(It.IsAny<string>(), default), Times.Never);
        }

        [Fact]
        public async Task AFailureToDelete_DoesNotStopTheNextFile_NorFailTheCall()
        {
            _courses.Setup(c => c.IsFileInUse(It.IsAny<string>(), default)).ReturnsAsync(false);
            _storage.Setup(s => s.DeleteAsync("bad.mp4")).ThrowsAsync(new InvalidOperationException("boom"));

            await _cleaner.DeleteUnusedAsync(new[] { "bad.mp4", "good.mp4" });

            _storage.Verify(s => s.DeleteAsync("good.mp4"), Times.Once);
        }
    }
}
