using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Microsoft.Extensions.Logging;

namespace Application.Features.Courses.Editing
{
    /// <summary>
    /// Deletes the files a teacher's change left behind, once nothing refers to them. Versions copy each other's links, so a
    /// file removed from the draft is often still the live version's: only a file no lesson, material or thumbnail holds goes.
    /// A failure to delete is logged and never fails the change that has already been saved.
    /// </summary>
    public class ReleasedFileCleaner
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IStorageService _storage;
        private readonly ILogger<ReleasedFileCleaner> _logger;

        public ReleasedFileCleaner(IUnitOfWork unitOfWork, IStorageService storage, ILogger<ReleasedFileCleaner> logger)
        {
            _unitOfWork = unitOfWork;
            _storage = storage;
            _logger = logger;
        }

        public async Task DeleteUnusedAsync(IEnumerable<string> urls)
        {
            var repository = _unitOfWork.GetRepository<ICourseRepository>();
            foreach (var url in urls.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct())
            {
                try
                {
                    if (!await repository.IsFileInUse(url))
                        await _storage.DeleteAsync(url);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not delete the unused file {Url}.", url);
                }
            }
        }
    }
}
