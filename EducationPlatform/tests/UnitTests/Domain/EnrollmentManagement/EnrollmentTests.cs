using Domain.Exceptions;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Domain.EnrollmentManagement.Enum;
using FluentAssertions;
using System;
using System.Linq;
using Xunit;

namespace UnitTests.DomainTests.EnrollmentManagement
{
    public class EnrollmentTests
    {
        // ======================= ENROLLMENT CONSTRUCTOR TESTS =======================
        [Fact]
        public void EnrollmentConstructor_EmptyEnrollmentId_ShouldThrowDomainException()
        {
            Action act = () => new Enrollment(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);
            act.Should().Throw<DomainException>().WithMessage("Enrollment ID cannot be empty");
        }

        [Fact]
        public void EnrollmentConstructor_EmptyStudentId_ShouldThrowDomainException()
        {
            Action act = () => new Enrollment(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), DateTime.UtcNow);
            act.Should().Throw<DomainException>().WithMessage("Student ID cannot be empty");
        }

        [Fact]
        public void EnrollmentConstructor_EmptyCourseId_ShouldThrowDomainException()
        {
            Action act = () => new Enrollment(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, DateTime.UtcNow);
            act.Should().Throw<DomainException>().WithMessage("Course ID cannot be empty");
        }

        [Fact]
        public void EnrollmentConstructor_ValidArguments_ShouldCreateSuccessfully()
        {
            var enrollmentId = Guid.NewGuid();
            var studentId = Guid.NewGuid();
            var courseId = Guid.NewGuid();
            var enrolledAt = DateTime.UtcNow;

            var enrollment = new Enrollment(enrollmentId, studentId, courseId, enrolledAt);

            enrollment.EnrollmentID.Should().Be(enrollmentId);
            enrollment.StudentID.Should().Be(studentId);
            enrollment.CourseID.Should().Be(courseId);
            enrollment.Status.Should().Be(EnrollmentStatus.Active);
            enrollment.EnrolledAt.Should().Be(enrolledAt);
            enrollment.CompletedAt.Should().BeNull();
            enrollment.CourseProgress.Should().NotBeNull();
            enrollment.CourseProgress.EnrollmentID.Should().Be(enrollmentId);
        }

        [Fact]
        public void Enrollment_CompleteEnrollment_ShouldSetCompletedAt()
        {
            var enrollment = new Enrollment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);
            var completedAt = DateTime.UtcNow;

            enrollment.CompleteEnrollment(completedAt);

            enrollment.CompletedAt.Should().Be(completedAt);
        }

        // ======================= COURSE PROGRESS LOGIC TESTS =======================
        [Fact]
        public void CourseProgressConstructor_EmptyIds_ShouldThrowDomainException()
        {
            Action act1 = () => new CourseProgress(Guid.Empty, Guid.NewGuid());
            act1.Should().Throw<DomainException>().WithMessage("Course progress ID cannot be empty");

            Action act2 = () => new CourseProgress(Guid.NewGuid(), Guid.Empty);
            act2.Should().Throw<DomainException>().WithMessage("Enrollment ID cannot be empty");
        }

        [Fact]
        public void CourseProgress_AddChapterProgress_ShouldAddAndReturnChapterProgress()
        {
            var enrollmentId = Guid.NewGuid();
            var progress = new CourseProgress(Guid.NewGuid(), enrollmentId);
            var chapterId = Guid.NewGuid();

            var chapterProgress = progress.AddChapterProgress(chapterId);

            chapterProgress.Should().NotBeNull();
            chapterProgress.ChapterID.Should().Be(chapterId);
            chapterProgress.CourseProgressID.Should().Be(progress.CourseProgressID);
            progress.ChapterProgresses.Should().Contain(chapterProgress);
        }

        [Fact]
        public void ChapterProgressConstructor_EmptyIds_ShouldThrowDomainException()
        {
            Action act1 = () => new ChapterProgress(Guid.Empty, Guid.NewGuid(), Guid.NewGuid());
            act1.Should().Throw<DomainException>().WithMessage("Chapter progress ID cannot be empty");

            Action act2 = () => new ChapterProgress(Guid.NewGuid(), Guid.Empty, Guid.NewGuid());
            act2.Should().Throw<DomainException>().WithMessage("Course progress ID cannot be empty");

            Action act3 = () => new ChapterProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty);
            act3.Should().Throw<DomainException>().WithMessage("Chapter ID cannot be empty");
        }

        [Fact]
        public void ChapterProgress_AddLessonProgress_ShouldAddAndReturnLessonProgress()
        {
            var chapterProgress = new ChapterProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var lessonId = Guid.NewGuid();

            var lessonProgress = chapterProgress.AddLessonProgress(lessonId);

            lessonProgress.Should().NotBeNull();
            lessonProgress.LessonID.Should().Be(lessonId);
            lessonProgress.ChapterProgressID.Should().Be(chapterProgress.ChapterProgressID);
            chapterProgress.LessonProgresses.Should().Contain(lessonProgress);
        }

        [Fact]
        public void LessonProgressConstructor_EmptyIds_ShouldThrowDomainException()
        {
            Action act1 = () => new LessonProgress(Guid.Empty, Guid.NewGuid(), Guid.NewGuid());
            act1.Should().Throw<DomainException>().WithMessage("Lesson progress ID cannot be empty");

            Action act2 = () => new LessonProgress(Guid.NewGuid(), Guid.Empty, Guid.NewGuid());
            act2.Should().Throw<DomainException>().WithMessage("Course progress ID cannot be empty"); // actual message in codebase is "Course progress ID cannot be empty"

            Action act3 = () => new LessonProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty);
            act3.Should().Throw<DomainException>().WithMessage("Lesson ID cannot be empty");
        }

        [Fact]
        public void LessonProgress_MarkCompleted_ShouldSetIsCompletedAndCompletedAt()
        {
            var lessonProgress = new LessonProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

            lessonProgress.MarkCompleted();

            lessonProgress.IsCompleted.Should().BeTrue();
            lessonProgress.CompletedAt.Should().NotBeNull();
            lessonProgress.CompletedAt!.Value.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
        }

        [Fact]
        public void LessonProgress_CalculateCorrectQuizRate_WithNoQuizzes_ShouldReturn100()
        {
            var lessonProgress = new LessonProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

            lessonProgress.CalculateCorrectQuizRate(0).Should().Be(100m);
        }

        [Fact]
        public void LessonProgress_CalculateCorrectQuizRate_WithQuizzes_ShouldReturnCorrectPercentage()
        {
            var lessonProgress = new LessonProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var quiz1 = lessonProgress.AddQuizProgress(Guid.NewGuid());
            var quiz2 = lessonProgress.AddQuizProgress(Guid.NewGuid());

            quiz1.RegisterAttempt(true); // correct
            quiz2.RegisterAttempt(false); // incorrect

            lessonProgress.CalculateCorrectQuizRate(2).Should().Be(50m);
        }

        [Fact]
        public void LessonProgress_CalculateCorrectQuizRate_CountsQuizzesNotYetAttempted()
        {
            var lessonProgress = new LessonProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            lessonProgress.AddQuizProgress(Guid.NewGuid()).RegisterAttempt(true);

            // One of four quizzes answered: the other three are still to do
            lessonProgress.CalculateCorrectQuizRate(4).Should().Be(25m);
        }

        [Fact]
        public void LessonProgress_RecalculateCompletion_ShouldMarkCompletedOnlyIfRateIs100()
        {
            var lessonProgress = new LessonProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var quiz = lessonProgress.AddQuizProgress(Guid.NewGuid());

            // Case 1: Rate is 0% -> Should not complete
            lessonProgress.RecalculateCompletion(1);
            lessonProgress.IsCompleted.Should().BeFalse();

            // Case 2: Rate is 100% -> Should complete
            quiz.RegisterAttempt(true);
            lessonProgress.RecalculateCompletion(1);
            lessonProgress.IsCompleted.Should().BeTrue();
        }

        [Fact]
        public void LessonProgress_OneCorrectQuizOfSeveral_DoesNotCompleteTheLesson()
        {
            var lessonProgress = new LessonProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            lessonProgress.AddQuizProgress(Guid.NewGuid()).RegisterAttempt(true);

            // The lesson has three quizzes, only one was answered so far
            lessonProgress.RecalculateCompletion(3);

            lessonProgress.IsCompleted.Should().BeFalse();
        }

        [Fact]
        public void LessonProgress_WithoutQuizzes_IsNotCompletedByRecalculation()
        {
            var lessonProgress = new LessonProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

            // Nothing to check, so nothing completes it but the student
            lessonProgress.RecalculateCompletion(0);

            lessonProgress.IsCompleted.Should().BeFalse();
        }

        [Fact]
        public void QuizProgressConstructor_EmptyIds_ShouldThrowDomainException()
        {
            Action act1 = () => new QuizProgress(Guid.Empty, Guid.NewGuid(), Guid.NewGuid());
            act1.Should().Throw<DomainException>().WithMessage("Quiz Progress ID cannot be empty");

            Action act2 = () => new QuizProgress(Guid.NewGuid(), Guid.Empty, Guid.NewGuid());
            act2.Should().Throw<DomainException>().WithMessage("Lesson progress ID cannot be empty");

            Action act3 = () => new QuizProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty);
            act3.Should().Throw<DomainException>().WithMessage("Quiz ID cannot be empty");
        }

        [Fact]
        public void QuizProgress_RegisterAttempt_ShouldIncrementAttemptCountAndSetIsCorrect()
        {
            var quizProgress = new QuizProgress(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

            // First attempt: incorrect
            quizProgress.RegisterAttempt(false);
            quizProgress.AttemptCount.Should().Be(1);
            quizProgress.IsCorrect.Should().BeFalse();
            quizProgress.LastAttemptAt.Should().NotBeNull();

            // Second attempt: correct
            quizProgress.RegisterAttempt(true);
            quizProgress.AttemptCount.Should().Be(2);
            quizProgress.IsCorrect.Should().BeTrue();
        }

        private static CourseStructure Structure(params (Guid Chapter, Guid[] Lessons)[] chapters) =>
            new(chapters.ToDictionary(
                c => c.Chapter,
                c => (IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>)c.Lessons.ToDictionary(l => l, _ => (IReadOnlySet<Guid>)new HashSet<Guid>())));

        [Fact]
        public void CourseProgress_RecalculateCompletion_ShouldCalculateCompletionRateAndMarkCompletedCorrectly()
        {
            var enrollment = new Enrollment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);
            var progress = enrollment.CourseProgress;

            // Setup: 2 chapters, 3 lessons total
            var (c1, c2) = (Guid.NewGuid(), Guid.NewGuid());
            var (l11, l12, l21) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var structure = Structure((c1, new[] { l11, l12 }), (c2, new[] { l21 }));

            var chapter1 = progress.AddChapterProgress(c1);
            var chapter2 = progress.AddChapterProgress(c2);
            var lesson1_1 = chapter1.AddLessonProgress(l11);
            var lesson1_2 = chapter1.AddLessonProgress(l12);
            var lesson2_1 = chapter2.AddLessonProgress(l21);

            // Initial: 0 completed lessons -> Rate = 0%
            progress.RecalculateCompletion(structure);
            progress.CompletionRate.Should().Be(0m);
            progress.IsCompleted.Should().BeFalse();

            // Complete 1 lesson -> Rate = 1/3 * 100 = 33.33%
            lesson1_1.MarkCompleted();
            progress.RecalculateCompletion(structure);
            progress.CompletionRate.Should().Be(33.33m);
            progress.IsCompleted.Should().BeFalse();
            chapter1.IsCompleted.Should().BeFalse(); // Not all lessons in chapter 1 are completed

            // Complete second lesson in chapter 1 -> Chapter 1 should be completed, Rate = 2/3 * 100 = 66.67%
            lesson1_2.MarkCompleted();
            progress.RecalculateCompletion(structure);
            progress.CompletionRate.Should().Be(66.67m);
            progress.IsCompleted.Should().BeFalse();
            chapter1.IsCompleted.Should().BeTrue();

            // Complete last lesson in chapter 2 -> Course progress should be fully completed, Rate = 100%
            lesson2_1.MarkCompleted();
            progress.RecalculateCompletion(structure);
            progress.CompletionRate.Should().Be(100m);
            progress.IsCompleted.Should().BeTrue();
            chapter2.IsCompleted.Should().BeTrue();
        }

        [Fact]
        public void CourseProgress_OneLessonDoneOfTen_IsTenPercent_NotComplete()
        {
            var progress = new Enrollment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow).CourseProgress;
            var chapterId = Guid.NewGuid();
            var lessons = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToArray();
            var structure = Structure((chapterId, lessons));

            // The student touched a single lesson, the other nine have no progress row at all
            progress.AddChapterProgress(chapterId).AddLessonProgress(lessons[0]).MarkCompleted();
            progress.RecalculateCompletion(structure);

            progress.CompletionRate.Should().Be(10m);
            progress.IsCompleted.Should().BeFalse();
        }

        [Fact]
        public void CourseProgress_IgnoresProgressOfLessonsThatLeftTheCourse()
        {
            var progress = new Enrollment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow).CourseProgress;
            var (chapterId, kept, removed) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var chapter = progress.AddChapterProgress(chapterId);
            chapter.AddLessonProgress(kept);
            chapter.AddLessonProgress(removed).MarkCompleted();

            progress.RecalculateCompletion(Structure((chapterId, new[] { kept })));

            progress.CompletionRate.Should().Be(0m);
            progress.IsCompleted.Should().BeFalse();
        }

        [Fact]
        public void CourseProgress_OfACourseWithoutLessons_IsNeverComplete()
        {
            var progress = new Enrollment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow).CourseProgress;

            progress.RecalculateCompletion(CourseStructure.Empty);

            progress.IsCompleted.Should().BeFalse();
            progress.CompletionRate.Should().Be(0m);
        }

        [Fact]
        public void CourseStructure_KnowsWhatBelongsToTheCourse()
        {
            var (chapterId, lessonId, quizId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var structure = new CourseStructure(new Dictionary<Guid, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>>
            {
                [chapterId] = new Dictionary<Guid, IReadOnlySet<Guid>> { [lessonId] = new HashSet<Guid> { quizId } }
            });

            structure.ContainsChapter(chapterId).Should().BeTrue();
            structure.ContainsLesson(chapterId, lessonId).Should().BeTrue();
            structure.ContainsQuiz(chapterId, lessonId, quizId).Should().BeTrue();
            structure.QuizCount(chapterId, lessonId).Should().Be(1);
            structure.TotalLessons.Should().Be(1);

            // A real lesson under the wrong chapter, an unknown quiz: both are foreign
            structure.ContainsLesson(Guid.NewGuid(), lessonId).Should().BeFalse();
            structure.ContainsQuiz(chapterId, lessonId, Guid.NewGuid()).Should().BeFalse();
        }
    }
}
