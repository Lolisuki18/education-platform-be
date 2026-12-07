namespace Domain.EnrollmentManagement.Entity
{
    /// <summary>
    /// The chapters, lessons and quizzes a course consists of right now. Progress is always measured against this,
    /// never against the progress rows themselves: those exist only for what a student has touched, so counting them
    /// would call a course finished after its first lesson.
    /// </summary>
    public sealed class CourseStructure
    {
        public static readonly CourseStructure Empty = new(new Dictionary<Guid, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>>());

        private readonly IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>> chapters;

        /// <param name="chapters">chapter id → lesson id → ids of the quizzes of that lesson</param>
        public CourseStructure(IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>> chapters)
        {
            this.chapters = chapters;
        }

        public int TotalLessons => chapters.Values.Sum(lessons => lessons.Count);

        public bool ContainsChapter(Guid chapterId) => chapters.ContainsKey(chapterId);

        public bool ContainsLesson(Guid chapterId, Guid lessonId) =>
            chapters.TryGetValue(chapterId, out var lessons) && lessons.ContainsKey(lessonId);

        public bool ContainsQuiz(Guid chapterId, Guid lessonId, Guid quizId) =>
            chapters.TryGetValue(chapterId, out var lessons)
            && lessons.TryGetValue(lessonId, out var quizzes)
            && quizzes.Contains(quizId);

        public int LessonCount(Guid chapterId) =>
            chapters.TryGetValue(chapterId, out var lessons) ? lessons.Count : 0;

        public int QuizCount(Guid chapterId, Guid lessonId) =>
            chapters.TryGetValue(chapterId, out var lessons) && lessons.TryGetValue(lessonId, out var quizzes)
                ? quizzes.Count
                : 0;
    }
}
