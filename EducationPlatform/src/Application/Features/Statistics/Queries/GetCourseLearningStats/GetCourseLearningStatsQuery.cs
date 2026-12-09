using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Enum;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Statistics.Queries.GetCourseLearningStats
{
    /// <summary>
    /// How the students of one course are doing, lesson by lesson, for its teacher: where they stop and which questions trip them up.
    /// The lessons are those of the version on sale; students still on an older version count through the lessons they were
    /// copied from, so a lesson that did not change keeps its history.
    /// </summary>
    public class GetCourseLearningStatsQuery : IRequest<CourseLearningStatsDTO>
    {
        public Guid CourseID { get; set; }
    }

    public class QuizStatsDTO
    {
        public Guid QuizID { get; set; }
        public string Question { get; set; } = string.Empty;

        /// <summary>Students who have answered it at least once.</summary>
        public int Students { get; set; }
        public int CorrectStudents { get; set; }

        /// <summary>Share of those students whose answer is right, 0-100.</summary>
        public decimal CorrectRate { get; set; }
        public decimal AverageAttempts { get; set; }
    }

    public class LessonStatsDTO
    {
        public Guid LessonID { get; set; }
        public string Title { get; set; } = string.Empty;

        /// <summary>Students who have the lesson in their version of the course.</summary>
        public int Learners { get; set; }
        public int Completed { get; set; }

        /// <summary>Share of the learners who finished it, 0-100.</summary>
        public decimal CompletionRate { get; set; }
        public List<QuizStatsDTO> Quizzes { get; set; } = new();
    }

    public class ChapterStatsDTO
    {
        public Guid ChapterID { get; set; }
        public string Title { get; set; } = string.Empty;
        public List<LessonStatsDTO> Lessons { get; set; } = new();
    }

    public class CourseLearningStatsDTO
    {
        public Guid CourseID { get; set; }
        public int Enrollments { get; set; }

        /// <summary>Students who have started learning (some progress was recorded).</summary>
        public int StartedStudents { get; set; }
        public int CompletedStudents { get; set; }

        /// <summary>Average completion rate of the students who started, 0-100.</summary>
        public decimal AverageCompletionRate { get; set; }
        public List<ChapterStatsDTO> Chapters { get; set; } = new();

        /// <summary>The lessons students finish least often (at least one learner), the places they give up.</summary>
        public List<LessonStatsDTO> MostAbandonedLessons { get; set; } = new();

        /// <summary>The questions answered right least often.</summary>
        public List<QuizStatsDTO> HardestQuizzes { get; set; } = new();
    }

    public class GetCourseLearningStatsQueryHandler : IRequestHandler<GetCourseLearningStatsQuery, CourseLearningStatsDTO>
    {
        private const int TopCount = 5;

        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetCourseLearningStatsQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<CourseLearningStatsDTO> Handle(GetCourseLearningStatsQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            // A course of somebody else does not exist for this teacher
            var owns = await _db.Courses.AsNoTracking()
                .AnyAsync(c => c.CourseID == request.CourseID && c.TeacherID == _currentUser.Id.Value, ct);
            if (!owns)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            var liveVersionId = await _db.CourseVersions.AsNoTracking()
                .Where(v => v.CourseID == request.CourseID && v.Status == CourseVersionStatus.Published)
                .Select(v => (Guid?)v.CourseVersionID)
                .SingleOrDefaultAsync(ct);

            var enrollments = await _db.Enrollments.AsNoTracking()
                .Where(e => e.CourseID == request.CourseID)
                .Select(e => new
                {
                    Started = e.CourseProgress.ChapterProgresses.Any(),
                    Done = e.CourseProgress.IsCompleted,
                    Rate = e.CourseProgress.CompletionRate
                })
                .ToListAsync(ct);
            var started = enrollments.Where(e => e.Started).ToList();

            var dto = new CourseLearningStatsDTO
            {
                CourseID = request.CourseID,
                Enrollments = enrollments.Count,
                StartedStudents = started.Count,
                CompletedStudents = enrollments.Count(e => e.Done),
                AverageCompletionRate = started.Count == 0 ? 0 : Math.Round(started.Average(e => e.Rate), 2)
            };
            if (liveVersionId == null)
                return dto;

            // Progress counted by the lesson (or quiz) an element was first copied from, so every version adds up
            var lessonProgresses = _db.Enrollments.AsNoTracking()
                .Where(e => e.CourseID == request.CourseID)
                .SelectMany(e => e.CourseProgress.ChapterProgresses)
                .SelectMany(cp => cp.LessonProgresses);

            var lessonCounts = (await lessonProgresses
                .Select(lp => new { Key = lp.Lesson.SourceLessonID ?? lp.LessonID, lp.IsCompleted })
                .GroupBy(x => x.Key)
                .Select(g => new { Key = g.Key, Learners = g.Count(), Completed = g.Count(x => x.IsCompleted) })
                .ToListAsync(ct)).ToDictionary(x => x.Key);

            var quizCounts = (await lessonProgresses
                .SelectMany(lp => lp.QuizProgresses)
                .Where(qp => qp.AttemptCount > 0)
                .Select(qp => new { Key = qp.Quiz.SourceQuizID ?? qp.QuizID, qp.IsCorrect, qp.AttemptCount })
                .GroupBy(x => x.Key)
                .Select(g => new
                {
                    Key = g.Key,
                    Students = g.Count(),
                    Correct = g.Count(x => x.IsCorrect),
                    Attempts = g.Sum(x => x.AttemptCount)
                })
                .ToListAsync(ct)).ToDictionary(x => x.Key);

            var chapters = await _db.Chapters.AsNoTracking()
                .Where(c => c.CourseVersionID == liveVersionId.Value)
                .OrderBy(c => c.Order)
                .Select(c => new
                {
                    c.ChapterID,
                    c.Title,
                    Lessons = c.Lessons.OrderBy(l => l.Order).Select(l => new
                    {
                        l.LessonID,
                        l.SourceLessonID,
                        l.Title,
                        Quizzes = l.Quizzes.Select(q => new { q.QuizID, q.SourceQuizID, q.Question }).ToList()
                    }).ToList()
                })
                .ToListAsync(ct);

            foreach (var chapter in chapters)
            {
                var chapterDto = new ChapterStatsDTO { ChapterID = chapter.ChapterID, Title = chapter.Title };
                foreach (var lesson in chapter.Lessons)
                {
                    lessonCounts.TryGetValue(lesson.SourceLessonID ?? lesson.LessonID, out var counts);
                    var lessonDto = new LessonStatsDTO
                    {
                        LessonID = lesson.LessonID,
                        Title = lesson.Title,
                        Learners = counts?.Learners ?? 0,
                        Completed = counts?.Completed ?? 0
                    };
                    lessonDto.CompletionRate = lessonDto.Learners == 0 ? 0 : Math.Round((decimal)lessonDto.Completed * 100 / lessonDto.Learners, 2);

                    foreach (var quiz in lesson.Quizzes)
                    {
                        quizCounts.TryGetValue(quiz.SourceQuizID ?? quiz.QuizID, out var q);
                        lessonDto.Quizzes.Add(new QuizStatsDTO
                        {
                            QuizID = quiz.QuizID,
                            Question = quiz.Question,
                            Students = q?.Students ?? 0,
                            CorrectStudents = q?.Correct ?? 0,
                            CorrectRate = q == null || q.Students == 0 ? 0 : Math.Round((decimal)q.Correct * 100 / q.Students, 2),
                            AverageAttempts = q == null || q.Students == 0 ? 0 : Math.Round((decimal)q.Attempts / q.Students, 2)
                        });
                    }

                    chapterDto.Lessons.Add(lessonDto);
                }
                dto.Chapters.Add(chapterDto);
            }

            var lessons = dto.Chapters.SelectMany(c => c.Lessons).ToList();
            dto.MostAbandonedLessons = lessons.Where(l => l.Learners > 0)
                .OrderBy(l => l.CompletionRate).ThenByDescending(l => l.Learners).Take(TopCount).ToList();
            dto.HardestQuizzes = lessons.SelectMany(l => l.Quizzes).Where(q => q.Students > 0)
                .OrderBy(q => q.CorrectRate).ThenByDescending(q => q.Students).Take(TopCount).ToList();

            return dto;
        }
    }
}
