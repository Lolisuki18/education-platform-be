namespace Domain.EnrollmentManagement.ValueObject
{
    /// <summary>What moving an enrollment to the version on sale would do to the student's progress, worked out without changing anything.</summary>
    public sealed class UpgradePreview
    {
        public Guid FromVersionID { get; init; }
        public Guid ToVersionID { get; init; }

        public decimal CurrentCompletionRate { get; init; }

        /// <summary>The completion rate right after the move.</summary>
        public decimal ProjectedCompletionRate { get; init; }

        /// <summary>Lessons the student finished that stay finished.</summary>
        public int KeptCompletedLessons { get; init; }

        /// <summary>Lessons the new version no longer has.</summary>
        public List<UpgradeLesson> RemovedLessons { get; init; } = new();

        /// <summary>Lessons that only the new version has.</summary>
        public List<UpgradeLesson> NewLessons { get; init; } = new();

        /// <summary>Finished lessons that have to be done again because the right answer of one of their quizzes changed.</summary>
        public List<UpgradeLesson> LessonsToRedo { get; init; } = new();
    }

    public sealed record UpgradeLesson(Guid LessonID, string Title, bool WasCompleted);
}
