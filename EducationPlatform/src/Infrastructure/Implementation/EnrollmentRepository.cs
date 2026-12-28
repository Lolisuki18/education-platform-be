using System.Text;
using Application.Exceptions;
using Domain.Common.Interfaces;
using Infrastructure.Persistence;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Implementation
{
    public partial class EnrollmentRepository :
        GenericRepository<Enrollment>,
        IEnrollmentRepository
    {
        #region Attributes
        #endregion

        #region Properties
        #endregion

        public EnrollmentRepository(EducationPlatformDBContext context) : base(context) { }

        #region Methods

        public async Task<IEnumerable<Enrollment>> GetStudentEnrollments(Guid studentId, int pageIndex = 1, int pageSize = 10, CancellationToken cancellationToken = default)
        {
            return await context.Enrollments
                .AsNoTracking()
                .Include(e => e.Course)
                .Include(e => e.CourseProgress)
                .Where(e => e.StudentID == studentId)
                .OrderByDescending(e => e.EnrolledAt)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);
        }

        public async Task<int> CountStudentEnrollments(Guid studentId, CancellationToken cancellationToken = default)
        {
            return await context.Enrollments
                .AsNoTracking()
                .CountAsync(e => e.StudentID == studentId, cancellationToken);
        }

        public async Task<bool> IsStudentEnrolled(Guid studentId, Guid courseId, CancellationToken cancellationToken = default)
        {
            return await context.Enrollments
                .AsNoTracking()
                .AnyAsync(e => e.StudentID == studentId && e.CourseID == courseId, cancellationToken);
        }

        public async Task<Enrollment?> GetEnrollmentDetailByID(Guid enrollmentId, CancellationToken cancellationToken = default)
        {
            return await context.Enrollments
                .AsNoTracking()
                .AsSplitQuery()
                .Include(e => e.Course)
                    .ThenInclude(c => c.Versions)
                .Include(e => e.Course)
                    .ThenInclude(c => c.Teacher)
                .Include(e => e.Course)
                    .ThenInclude(c => c.Grade)
                .Include(e => e.Course)
                    .ThenInclude(c => c.Subject)
                .Include(e => e.Course)
                    .ThenInclude(c => c.ViolatedPolicies)
                        .ThenInclude(vp => vp.Policy)
                            .ThenInclude(p => p.PolicyRules)
                .Include(e => e.Course)
                    .ThenInclude(c => c.Chapters)
                        .ThenInclude(ch => ch.Lessons)
                            .ThenInclude(l => l.Quizzes)
                                .ThenInclude(q => q.Answer)
                .Include(e => e.CourseProgress)
                    .ThenInclude(cp => cp.ChapterProgresses)
                        .ThenInclude(chp => chp.LessonProgresses)
                            .ThenInclude(lp => lp.QuizProgresses)
                                .ThenInclude(qp => qp.Quiz)
                .Include(e => e.CourseProgress)
                    .ThenInclude(cp => cp.ChapterProgresses)
                        .ThenInclude(chp => chp.LessonProgresses)
                            .ThenInclude(lp => lp.Lesson)
                .FirstOrDefaultAsync(e => e.EnrollmentID == enrollmentId, cancellationToken);
        }

        public async Task<List<Guid>> GetEnrolledStudentIdsByCourseId(Guid courseId, CancellationToken cancellationToken = default)
        {
            return await context.Enrollments
                .Where(e => e.CourseID == courseId)
                .Select(e => e.StudentID)
                .Distinct()
                .ToListAsync(cancellationToken);
        }

        public async Task<List<Guid>> GetStudentsStillOnOlderVersion(Guid courseId, Guid currentVersionId, CancellationToken cancellationToken = default)
        {
            return await context.Enrollments
                .AsNoTracking()
                .Where(e => e.CourseID == courseId
                            && e.CourseVersionID != currentVersionId
                            && e.CourseProgress.ChapterProgresses.Any())
                .Select(e => e.StudentID)
                .Distinct()
                .ToListAsync(cancellationToken);
        }

        public async Task UpsertLessonProgress(Guid enrollmentId, Guid chapterId, Guid lessonId, bool isCompleted, int? positionSeconds = null, CancellationToken cancellationToken = default)
        {
            var (enrollment, cp, structure) = await LoadProgressAsync(enrollmentId, cancellationToken);

            // The ids come from the client: a lesson that is not part of the enrolled course must not leave a trace
            if (!structure.ContainsLesson(chapterId, lessonId))
                throw new BadRequestException("The lesson does not belong to the course of this enrollment.");

            var chp = GetOrAddChapterProgress(cp, chapterId);
            var lp = GetOrAddLessonProgress(chp, lessonId);

            // The student marks a lesson without quizzes as done. A lesson with quizzes is done when its quizzes are
            // answered correctly, whatever the client says.
            if (isCompleted && !lp.IsCompleted && structure.QuizCount(chapterId, lessonId) == 0)
                lp.MarkCompleted();

            if (positionSeconds.HasValue)
                lp.WatchedUpTo(positionSeconds.Value);

            enrollment.RecordActivity();
            Recalculate(enrollment, cp, structure);
        }

        public async Task<(bool isCorrect, List<string> correctAnswers, string explanation)> UpsertQuizProgress(
            Guid enrollmentId,
            Guid chapterId,
            Guid lessonId,
            Guid quizId,
            List<string> submittedAnswers,
            CancellationToken cancellationToken = default)
        {
            var (enrollment, cp, structure) = await LoadProgressAsync(enrollmentId, cancellationToken);

            // Answering a quiz of another course would reveal whether a guess is right: only this course's quizzes exist here
            if (!structure.ContainsQuiz(chapterId, lessonId, quizId))
                throw new BadRequestException("The quiz does not belong to the course of this enrollment.");

            var chp = GetOrAddChapterProgress(cp, chapterId);
            var lp = GetOrAddLessonProgress(chp, lessonId);

            // Load Quiz with Answer
            var quiz = await context.Quizzes
                .Include(q => q.Answer)
                .FirstOrDefaultAsync(q => q.QuizID == quizId, cancellationToken);

            if (quiz == null)
                throw new NotFoundException("Quiz not found");

            // Normalize submitted answers
            var submitted = submittedAnswers?
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(NormalizeAnswer)
                .ToList() ?? new List<string>();

            // Normalize correct answers
            var correct = quiz.Answer.CorrectAnswers
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(NormalizeAnswer)
                .ToList();

            bool isCorrect;

            if (quiz.Answer.Type == Domain.CourseManagement.Enum.QuizType.SingleChoice ||
                quiz.Answer.Type == Domain.CourseManagement.Enum.QuizType.TrueFalse)
            {
                isCorrect = submitted.Count == 1 && correct.Contains(submitted.First());
            }
            else
            {
                isCorrect =
                    submitted.Count > 0 &&
                    submitted.Count == correct.Count &&
                    submitted.All(correct.Contains);
            }

            // QuizProgress
            var qp = lp.QuizProgresses.FirstOrDefault(x => x.QuizID == quizId);
            if (qp == null)
            {
                qp = lp.AddQuizProgress(quizId);
                context.QuizProgresses.Add(qp);
            }

            qp.RegisterAttempt(isCorrect);
            enrollment.RecordActivity();

            Recalculate(enrollment, cp, structure);

            return (isCorrect, correct, quiz.Note ?? "No explanation provided.");
        }

        public async Task MigrateToLiveVersion(Guid enrollmentId, CancellationToken cancellationToken = default)
        {
            var (enrollment, cp, _) = await LoadProgressAsync(enrollmentId, cancellationToken);

            var liveVersionId = await FindVersionToMoveToAsync(enrollment, cancellationToken);

            var map = await BuildContentMapAsync(enrollment.CourseVersionID, liveVersionId, cancellationToken);
            enrollment.MoveToVersion(liveVersionId, map);

            // The rate is now measured against the new version
            Recalculate(enrollment, cp, await LoadStructureAsync(liveVersionId, cancellationToken));

            await MoveSubmissionsAsync(enrollment.EnrollmentID, liveVersionId, cancellationToken);
        }

        /// <summary>
        /// Answers to assignments follow the student to the same assignment of the new version (the one copied from the same
        /// original). An assignment the new version does not have keeps its answer where it is.
        /// </summary>
        private async Task MoveSubmissionsAsync(Guid enrollmentId, Guid toVersionId, CancellationToken cancellationToken)
        {
            var submissions = await context.AssignmentSubmissions.Where(s => s.EnrollmentID == enrollmentId).ToListAsync(cancellationToken);
            if (submissions.Count == 0)
                return;

            var ids = submissions.Select(s => s.AssignmentID).ToList();
            var current = await context.Assignments.AsNoTracking()
                .Where(a => ids.Contains(a.AssignmentID))
                .Select(a => new { a.AssignmentID, Key = a.SourceAssignmentID ?? a.AssignmentID })
                .ToListAsync(cancellationToken);

            var target = (await context.Assignments.AsNoTracking()
                    .Where(a => context.Lessons.Any(l => l.LessonID == a.LessonID
                        && context.Chapters.Any(c => c.ChapterID == l.ChapterID && c.CourseVersionID == toVersionId)))
                    .Select(a => new { a.AssignmentID, Key = a.SourceAssignmentID ?? a.AssignmentID })
                    .ToListAsync(cancellationToken))
                .GroupBy(a => a.Key)
                .ToDictionary(g => g.Key, g => g.First().AssignmentID);

            foreach (var submission in submissions)
            {
                var key = current.FirstOrDefault(a => a.AssignmentID == submission.AssignmentID)?.Key;
                if (key != null && target.TryGetValue(key.Value, out var newId) && newId != submission.AssignmentID)
                    submission.MoveToAssignment(newId);
            }
        }

        /// <summary>The version on sale, when the enrollment is not on it already.</summary>
        private async Task<Guid> FindVersionToMoveToAsync(Enrollment enrollment, CancellationToken cancellationToken)
        {
            var liveVersionId = await context.Set<Domain.CourseManagement.Entity.CourseVersion>().AsNoTracking()
                .Where(v => v.CourseID == enrollment.CourseID && v.Status == Domain.CourseManagement.Enum.CourseVersionStatus.Published)
                .Select(v => v.CourseVersionID)
                .FirstOrDefaultAsync(cancellationToken);

            if (liveVersionId == Guid.Empty)
                throw new BadRequestException("The course has no version on sale to move to.");
            if (liveVersionId == enrollment.CourseVersionID)
                throw new BadRequestException("You are already on the latest version of this course.");

            return liveVersionId;
        }

        public async Task<Domain.EnrollmentManagement.ValueObject.UpgradePreview> PreviewUpgrade(Guid enrollmentId, CancellationToken cancellationToken = default)
        {
            var enrollment = await context.Enrollments.AsNoTracking()
                .FirstOrDefaultAsync(e => e.EnrollmentID == enrollmentId, cancellationToken)
                ?? throw new NotFoundException("Enrollment not found");

            var toVersionId = await FindVersionToMoveToAsync(enrollment, cancellationToken);
            var map = await BuildContentMapAsync(enrollment.CourseVersionID, toVersionId, cancellationToken);

            async Task<List<(Guid LessonID, string Title)>> LessonsOf(Guid versionId) =>
                (await context.Lessons.AsNoTracking()
                    .Where(l => context.Chapters.Any(c => c.ChapterID == l.ChapterID && c.CourseVersionID == versionId))
                    .Select(l => new { l.LessonID, l.Title })
                    .ToListAsync(cancellationToken))
                .Select(l => (l.LessonID, l.Title))
                .ToList();

            var oldLessons = await LessonsOf(enrollment.CourseVersionID);
            var newLessons = await LessonsOf(toVersionId);

            var progress = await context.CourseProgresses.AsNoTracking()
                .Where(c => c.EnrollmentID == enrollmentId)
                .SelectMany(c => c.ChapterProgresses)
                .SelectMany(ch => ch.LessonProgresses)
                .Select(lp => new { lp.LessonID, lp.IsCompleted, Quizzes = lp.QuizProgresses.Select(q => q.QuizID).ToList() })
                .ToListAsync(cancellationToken);
            var progressByLesson = progress.ToDictionary(p => p.LessonID);

            Domain.EnrollmentManagement.ValueObject.UpgradeLesson Describe(Guid id, string title) =>
                new(id, title, progressByLesson.TryGetValue(id, out var p) && p.IsCompleted);

            var removed = oldLessons.Where(l => !map.Lessons.ContainsKey(l.LessonID)).Select(l => Describe(l.LessonID, l.Title)).ToList();
            var mappedTargets = map.Lessons.Values.ToHashSet();
            var added = newLessons.Where(l => !mappedTargets.Contains(l.LessonID)).Select(l => new Domain.EnrollmentManagement.ValueObject.UpgradeLesson(l.LessonID, l.Title, false)).ToList();

            var redo = oldLessons
                .Where(l => map.Lessons.ContainsKey(l.LessonID)
                            && progressByLesson.TryGetValue(l.LessonID, out var p)
                            && p.IsCompleted
                            && p.Quizzes.Any(map.ChangedQuizzes.Contains))
                .Select(l => Describe(l.LessonID, l.Title))
                .ToList();
            var redoIds = redo.Select(r => r.LessonID).ToHashSet();

            var kept = oldLessons.Count(l => map.Lessons.ContainsKey(l.LessonID)
                                             && progressByLesson.TryGetValue(l.LessonID, out var p) && p.IsCompleted
                                             && !redoIds.Contains(l.LessonID));

            var currentRate = await context.CourseProgresses.AsNoTracking()
                .Where(c => c.EnrollmentID == enrollmentId)
                .Select(c => c.CompletionRate)
                .FirstOrDefaultAsync(cancellationToken);

            return new Domain.EnrollmentManagement.ValueObject.UpgradePreview
            {
                FromVersionID = enrollment.CourseVersionID,
                ToVersionID = toVersionId,
                CurrentCompletionRate = currentRate,
                ProjectedCompletionRate = newLessons.Count == 0 ? 0 : Math.Round((decimal)kept * 100 / newLessons.Count, 2),
                KeptCompletedLessons = kept,
                RemovedLessons = removed,
                NewLessons = added,
                LessonsToRedo = redo
            };
        }

        private async Task<Domain.CourseManagement.ValueObject.ContentMap> BuildContentMapAsync(
            Guid fromVersionId, Guid toVersionId, CancellationToken cancellationToken)
        {
            var chapters = await context.Chapters.AsNoTracking()
                .Where(c => c.CourseVersionID == fromVersionId || c.CourseVersionID == toVersionId)
                .Select(c => new { c.ChapterID, c.SourceChapterID, c.CourseVersionID })
                .ToListAsync(cancellationToken);
            var chapterIds = chapters.Select(c => c.ChapterID).ToList();
            var versionOf = chapters.ToDictionary(c => c.ChapterID, c => c.CourseVersionID);

            var lessons = await context.Lessons.AsNoTracking()
                .Where(l => chapterIds.Contains(l.ChapterID))
                .Select(l => new { l.LessonID, l.SourceLessonID, l.ChapterID })
                .ToListAsync(cancellationToken);
            var lessonIds = lessons.Select(l => l.LessonID).ToList();
            var lessonVersion = lessons.ToDictionary(l => l.LessonID, l => versionOf[l.ChapterID]);

            var quizzes = await context.Quizzes.AsNoTracking()
                .Where(q => lessonIds.Contains(q.LessonID))
                .Select(q => new { q.QuizID, q.SourceQuizID, q.LessonID, q.Answer })
                .ToListAsync(cancellationToken);

            // A quiz whose right answer changed does not carry the student's result over
            var quizLinks = Domain.CourseManagement.ValueObject.ContentMap.Link(
                quizzes.Where(q => lessonVersion[q.LessonID] == fromVersionId).Select(q => (q.QuizID, q.SourceQuizID)),
                quizzes.Where(q => lessonVersion[q.LessonID] == toVersionId).Select(q => (q.QuizID, q.SourceQuizID)));
            var answers = quizzes.ToDictionary(q => q.QuizID, q => q.Answer);
            var changedQuizzes = quizLinks
                .Where(l => !answers[l.Key].SameOutcomeAs(answers[l.Value]))
                .Select(l => l.Key)
                .ToHashSet();
            var sameQuizzes = quizLinks.Where(l => !changedQuizzes.Contains(l.Key)).ToDictionary(l => l.Key, l => l.Value);

            return new Domain.CourseManagement.ValueObject.ContentMap(
                Domain.CourseManagement.ValueObject.ContentMap.Link(
                    chapters.Where(c => c.CourseVersionID == fromVersionId).Select(c => (c.ChapterID, c.SourceChapterID)),
                    chapters.Where(c => c.CourseVersionID == toVersionId).Select(c => (c.ChapterID, c.SourceChapterID))),
                Domain.CourseManagement.ValueObject.ContentMap.Link(
                    lessons.Where(l => lessonVersion[l.LessonID] == fromVersionId).Select(l => (l.LessonID, l.SourceLessonID)),
                    lessons.Where(l => lessonVersion[l.LessonID] == toVersionId).Select(l => (l.LessonID, l.SourceLessonID))),
                sameQuizzes,
                changedQuizzes);
        }

        /// <summary>The enrollment, its progress (created on first use) and the course it is measured against.</summary>
        private async Task<(Enrollment Enrollment, CourseProgress Progress, CourseStructure Structure)> LoadProgressAsync(
            Guid enrollmentId, CancellationToken cancellationToken)
        {
            // Locks the enrollment row until the surrounding transaction ends: two requests for the same enrollment (a phone
            // and a laptop, a double tap) take turns instead of both creating the same progress rows
            var enrollment = (await context.Enrollments
                    .FromSqlInterpolated($"SELECT * FROM \"Enrollments\" WHERE \"EnrollmentID\" = {enrollmentId} FOR UPDATE")
                    .ToListAsync(cancellationToken))
                .FirstOrDefault()
                ?? throw new NotFoundException("Enrollment not found");

            var cp = await context.CourseProgresses
                .Include(x => x.ChapterProgresses)
                    .ThenInclude(chp => chp.LessonProgresses)
                        .ThenInclude(lp => lp.QuizProgresses)
                .FirstOrDefaultAsync(x => x.EnrollmentID == enrollmentId, cancellationToken);

            if (cp == null)
            {
                cp = new CourseProgress(Guid.NewGuid(), enrollmentId);
                context.CourseProgresses.Add(cp);
            }

            return (enrollment, cp, await LoadStructureAsync(enrollment.CourseVersionID, cancellationToken));
        }

        /// <summary>The structure of the version the student is pinned to: later versions do not change what they have to finish.</summary>
        private async Task<CourseStructure> LoadStructureAsync(Guid courseVersionId, CancellationToken cancellationToken)
        {
            var chapterIds = await context.Chapters.AsNoTracking()
                .Where(c => c.CourseVersionID == courseVersionId)
                .Select(c => c.ChapterID)
                .ToListAsync(cancellationToken);

            var lessons = await context.Lessons.AsNoTracking()
                .Where(l => chapterIds.Contains(l.ChapterID))
                .Select(l => new { l.LessonID, l.ChapterID })
                .ToListAsync(cancellationToken);

            var lessonIds = lessons.Select(l => l.LessonID).ToList();
            var quizzesByLesson = (await context.Quizzes.AsNoTracking()
                    .Where(q => lessonIds.Contains(q.LessonID))
                    .Select(q => new { q.QuizID, q.LessonID })
                    .ToListAsync(cancellationToken))
                .GroupBy(q => q.LessonID)
                .ToDictionary(g => g.Key, g => (IReadOnlySet<Guid>)g.Select(q => q.QuizID).ToHashSet());

            var chapters = chapterIds.ToDictionary(
                id => id,
                id => (IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>)lessons
                    .Where(l => l.ChapterID == id)
                    .ToDictionary(
                        l => l.LessonID,
                        l => quizzesByLesson.TryGetValue(l.LessonID, out var quizzes) ? quizzes : new HashSet<Guid>()));

            return new CourseStructure(chapters);
        }

        private ChapterProgress GetOrAddChapterProgress(CourseProgress cp, Guid chapterId)
        {
            var chp = cp.ChapterProgresses.FirstOrDefault(x => x.ChapterID == chapterId);
            if (chp == null)
            {
                chp = cp.AddChapterProgress(chapterId);
                context.ChapterProgresses.Add(chp);
            }

            return chp;
        }

        private LessonProgress GetOrAddLessonProgress(ChapterProgress chp, Guid lessonId)
        {
            var lp = chp.LessonProgresses.FirstOrDefault(x => x.LessonID == lessonId);
            if (lp == null)
            {
                lp = chp.AddLessonProgress(lessonId);
                context.LessonProgresses.Add(lp);
            }

            return lp;
        }

        private static void Recalculate(Enrollment enrollment, CourseProgress cp, CourseStructure structure)
        {
            cp.RecalculateCompletion(structure);

            if (cp.IsCompleted && enrollment.CompletedAt == null)
                enrollment.CompleteEnrollment(null);
        }

        public async Task<Enrollment?> GetEnrollmentStatistic(Guid enrollmentId, CancellationToken cancellationToken = default)
        {
            return await context.Enrollments
                .AsNoTracking()
                .AsSplitQuery()
                .Include(e => e.Course)
                .Include(e => e.CourseProgress)
                    .ThenInclude(cp => cp.ChapterProgresses)
                        .ThenInclude(chp => chp.LessonProgresses)
                            .ThenInclude(lp => lp.QuizProgresses)
                .Include(e => e.CourseProgress)
                    .ThenInclude(cp => cp.ChapterProgresses)
                        .ThenInclude(chp => chp.LessonProgresses)
                            .ThenInclude(lp => lp.Lesson)
                .FirstOrDefaultAsync(e => e.EnrollmentID == enrollmentId, cancellationToken);
        }

        private static string NormalizeAnswer(string value)
        {
            return value
                .Replace("[", "")
                .Replace("]", "")
                .Replace("\"", "")
                .Trim()
                .Normalize(NormalizationForm.FormC)
                .ToLowerInvariant();
        }

        #endregion
    }
}

