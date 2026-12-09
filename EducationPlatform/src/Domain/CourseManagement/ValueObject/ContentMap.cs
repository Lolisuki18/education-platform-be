namespace Domain.CourseManagement.ValueObject
{
    /// <summary>
    /// Which chapter, lesson and quiz of one version is which of another. A copy remembers the element it started from
    /// (the very first one, however many versions apart), so the two are the same element when they share that origin.
    /// What a version has no counterpart for is simply missing from the map.
    /// </summary>
    public sealed class ContentMap
    {
        public IReadOnlyDictionary<Guid, Guid> Chapters { get; }
        public IReadOnlyDictionary<Guid, Guid> Lessons { get; }
        public IReadOnlyDictionary<Guid, Guid> Quizzes { get; }

        /// <summary>
        /// Quizzes (ids in the old version) that still exist but whose right answer is not the same any more. They are not in
        /// <see cref="Quizzes"/>: what a student did on the old question says nothing about the new one.
        /// </summary>
        public IReadOnlySet<Guid> ChangedQuizzes { get; }

        public ContentMap(
            IReadOnlyDictionary<Guid, Guid> chapters,
            IReadOnlyDictionary<Guid, Guid> lessons,
            IReadOnlyDictionary<Guid, Guid> quizzes,
            IReadOnlySet<Guid>? changedQuizzes = null)
        {
            Chapters = chapters;
            Lessons = lessons;
            Quizzes = quizzes;
            ChangedQuizzes = changedQuizzes ?? new HashSet<Guid>();
        }

        /// <summary>from id → to id for the elements that exist on both sides. Each item is (its id, the element it was copied from).</summary>
        public static IReadOnlyDictionary<Guid, Guid> Link(
            IEnumerable<(Guid Id, Guid? Source)> from,
            IEnumerable<(Guid Id, Guid? Source)> to)
        {
            var target = new Dictionary<Guid, Guid>();
            foreach (var (id, source) in to)
                target.TryAdd(source ?? id, id);

            var map = new Dictionary<Guid, Guid>();
            foreach (var (id, source) in from)
            {
                if (target.TryGetValue(source ?? id, out var counterpart))
                    map[id] = counterpart;
            }

            return map;
        }
    }
}
