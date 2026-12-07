using Application.Results;

namespace Application.Common
{
    /// <summary>
    /// Empties the correct answers of every quiz in a DTO. An enrollment carries the course in several places (the
    /// course itself, the chapter of each chapter progress, the lesson of each lesson progress, the quiz of each quiz
    /// progress), and each of them has its own copy of the quizzes: clearing one is not enough.
    /// </summary>
    public static class QuizAnswerRedaction
    {
        public static EnrollmentDetailDTO HideCorrectAnswers(this EnrollmentDetailDTO enrollment)
        {
            Hide(enrollment.Course?.Chapters);

            foreach (var chapterProgress in enrollment.CourseProgress?.ChapterProgresses ?? new List<ChapterProgressDTO>())
            {
                if (chapterProgress.Chapter != null)
                    Hide(new[] { chapterProgress.Chapter });

                foreach (var lessonProgress in chapterProgress.LessonProgresses ?? new List<LessonProgressDTO>())
                {
                    Hide(lessonProgress.Lesson?.Quizzes);

                    foreach (var quizProgress in lessonProgress.QuizProgresses ?? new List<QuizProgressDTO>())
                        Hide(quizProgress.Quiz);
                }
            }

            return enrollment;
        }

        private static void Hide(IEnumerable<ChapterDTO>? chapters)
        {
            foreach (var lesson in chapters?.SelectMany(c => c.Lessons ?? new List<LessonDTO>()) ?? Enumerable.Empty<LessonDTO>())
                Hide(lesson.Quizzes);
        }

        private static void Hide(IEnumerable<QuizDTO>? quizzes)
        {
            foreach (var quiz in quizzes ?? Enumerable.Empty<QuizDTO>())
                Hide(quiz);
        }

        private static void Hide(QuizDTO? quiz)
        {
            if (quiz?.Answer == null)
                return;

            quiz.Answer.CorrectAnswers = new List<string>();
        }
    }
}
