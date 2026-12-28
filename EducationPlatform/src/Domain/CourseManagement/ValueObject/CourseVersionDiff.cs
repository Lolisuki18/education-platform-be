using Domain.CourseManagement.Entity;

namespace Domain.CourseManagement.ValueObject
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum ChangeKind
    {
        Added,
        Removed,
        Changed
    }

    /// <param name="Type">Chapter, Lesson, Quiz, Material or Assignment.</param>
    /// <param name="Path">Where it is: the chapter of a lesson, the lesson of a quiz, material or assignment.</param>
    /// <param name="Details">What changed, for <see cref="ChangeKind.Changed"/>.</param>
    public sealed record ContentChange(ChangeKind Kind, string Type, Guid ID, string Title, string? Path, IReadOnlyList<string> Details);

    /// <summary>
    /// What differs between two versions of a course's content: what a reviewer needs to see before approving a new version.
    /// Elements are matched through the element they were copied from, so a renamed lesson shows as changed, not as one removed
    /// and one added. Materials and assignments are not tracked that way: within a lesson both versions have, they are compared
    /// by what they say.
    /// </summary>
    public sealed class CourseVersionDiff
    {
        public Guid? FromVersionID { get; init; }
        public Guid ToVersionID { get; init; }
        public List<ContentChange> Changes { get; init; } = new();

        public int Added => Changes.Count(c => c.Kind == ChangeKind.Added);
        public int Removed => Changes.Count(c => c.Kind == ChangeKind.Removed);
        public int Changed => Changes.Count(c => c.Kind == ChangeKind.Changed);

        /// <summary>The content of <paramref name="from"/> (nothing, for a first version) against that of <paramref name="to"/>.</summary>
        public static CourseVersionDiff Between(Guid? fromVersionId, IEnumerable<Chapter> from, Guid toVersionId, IEnumerable<Chapter> to)
        {
            var fromChapters = from.OrderBy(c => c.Order).ToList();
            var toChapters = to.OrderBy(c => c.Order).ToList();
            var changes = new List<ContentChange>();

            // ----- Chapters
            var chapterMap = ContentMap.Link(
                fromChapters.Select(c => (c.ChapterID, c.SourceChapterID)),
                toChapters.Select(c => (c.ChapterID, c.SourceChapterID)));
            var oldChapters = fromChapters.ToDictionary(c => c.ChapterID);
            var newChapters = toChapters.ToDictionary(c => c.ChapterID);

            foreach (var chapter in fromChapters.Where(c => !chapterMap.ContainsKey(c.ChapterID)))
                changes.Add(new ContentChange(ChangeKind.Removed, "Chapter", chapter.ChapterID, chapter.Title, null, Array.Empty<string>()));
            foreach (var chapter in toChapters.Where(c => !chapterMap.Values.Contains(c.ChapterID)))
                changes.Add(new ContentChange(ChangeKind.Added, "Chapter", chapter.ChapterID, chapter.Title, null, Array.Empty<string>()));
            foreach (var (oldId, newId) in chapterMap)
            {
                var (before, after) = (oldChapters[oldId], newChapters[newId]);
                var details = new List<string>();
                Compare(details, "Title", before.Title, after.Title);
                Compare(details, "Description", before.Description, after.Description);
                if (before.Order != after.Order)
                    details.Add($"Position: {before.Order} -> {after.Order}");
                if (details.Count > 0)
                    changes.Add(new ContentChange(ChangeKind.Changed, "Chapter", newId, after.Title, null, details));
            }

            // ----- Lessons
            var fromLessons = fromChapters.SelectMany(c => c.Lessons.Select(l => (Chapter: c, Lesson: l))).ToList();
            var toLessons = toChapters.SelectMany(c => c.Lessons.Select(l => (Chapter: c, Lesson: l))).ToList();
            var lessonMap = ContentMap.Link(
                fromLessons.Select(x => (x.Lesson.LessonID, x.Lesson.SourceLessonID)),
                toLessons.Select(x => (x.Lesson.LessonID, x.Lesson.SourceLessonID)));
            var oldLessons = fromLessons.ToDictionary(x => x.Lesson.LessonID);
            var newLessons = toLessons.ToDictionary(x => x.Lesson.LessonID);

            foreach (var x in fromLessons.Where(x => !lessonMap.ContainsKey(x.Lesson.LessonID)))
                changes.Add(new ContentChange(ChangeKind.Removed, "Lesson", x.Lesson.LessonID, x.Lesson.Title, x.Chapter.Title, Array.Empty<string>()));
            foreach (var x in toLessons.Where(x => !lessonMap.Values.Contains(x.Lesson.LessonID)))
                changes.Add(new ContentChange(ChangeKind.Added, "Lesson", x.Lesson.LessonID, x.Lesson.Title, x.Chapter.Title, Array.Empty<string>()));
            foreach (var (oldId, newId) in lessonMap)
            {
                var (before, after) = (oldLessons[oldId], newLessons[newId]);
                var details = new List<string>();
                Compare(details, "Title", before.Lesson.Title, after.Lesson.Title);
                Compare(details, "Objectives", before.Lesson.Objectives, after.Lesson.Objectives);
                Compare(details, "Description", before.Lesson.Description, after.Lesson.Description);
                if (before.Lesson.VideoUrl != after.Lesson.VideoUrl)
                    details.Add("Video replaced");
                if (before.Lesson.IsPreview != after.Lesson.IsPreview)
                    details.Add(after.Lesson.IsPreview ? "Now a free preview" : "No longer a free preview");
                if (before.Lesson.Order != after.Lesson.Order)
                    details.Add($"Position: {before.Lesson.Order} -> {after.Lesson.Order}");
                if (details.Count > 0)
                    changes.Add(new ContentChange(ChangeKind.Changed, "Lesson", newId, after.Lesson.Title, after.Chapter.Title, details));

                CompareMaterials(changes, before.Lesson, after.Lesson);
                CompareAssignments(changes, before.Lesson, after.Lesson);
            }

            // ----- Quizzes
            var fromQuizzes = fromLessons.SelectMany(x => x.Lesson.Quizzes.Select(q => (x.Lesson, Quiz: q))).ToList();
            var toQuizzes = toLessons.SelectMany(x => x.Lesson.Quizzes.Select(q => (x.Lesson, Quiz: q))).ToList();
            var quizMap = ContentMap.Link(
                fromQuizzes.Select(x => (x.Quiz.QuizID, x.Quiz.SourceQuizID)),
                toQuizzes.Select(x => (x.Quiz.QuizID, x.Quiz.SourceQuizID)));
            var oldQuizzes = fromQuizzes.ToDictionary(x => x.Quiz.QuizID);
            var newQuizzes = toQuizzes.ToDictionary(x => x.Quiz.QuizID);

            foreach (var x in fromQuizzes.Where(x => !quizMap.ContainsKey(x.Quiz.QuizID)))
                changes.Add(new ContentChange(ChangeKind.Removed, "Quiz", x.Quiz.QuizID, x.Quiz.Question, x.Lesson.Title, Array.Empty<string>()));
            foreach (var x in toQuizzes.Where(x => !quizMap.Values.Contains(x.Quiz.QuizID)))
                changes.Add(new ContentChange(ChangeKind.Added, "Quiz", x.Quiz.QuizID, x.Quiz.Question, x.Lesson.Title, Array.Empty<string>()));
            foreach (var (oldId, newId) in quizMap)
            {
                var (before, after) = (oldQuizzes[oldId], newQuizzes[newId]);
                var details = new List<string>();
                Compare(details, "Question", before.Quiz.Question, after.Quiz.Question);
                if (!before.Quiz.Answer.SameOutcomeAs(after.Quiz.Answer))
                    details.Add("Right answer changed (students' results on it are not carried over)");
                else if (!SameItems(before.Quiz.Answer.Options, after.Quiz.Answer.Options))
                    details.Add("Options changed");
                if (details.Count > 0)
                    changes.Add(new ContentChange(ChangeKind.Changed, "Quiz", newId, after.Quiz.Question, after.Lesson.Title, details));
            }

            return new CourseVersionDiff { FromVersionID = fromVersionId, ToVersionID = toVersionId, Changes = changes };
        }

        private static void Compare(List<string> details, string what, string? before, string? after)
        {
            if (!string.Equals(before?.Trim(), after?.Trim(), StringComparison.Ordinal))
                details.Add($"{what}: \"{before}\" -> \"{after}\"");
        }

        private static bool SameItems(IEnumerable<string>? a, IEnumerable<string>? b) =>
            (a ?? Array.Empty<string>()).OrderBy(x => x).SequenceEqual((b ?? Array.Empty<string>()).OrderBy(x => x));

        private static void CompareMaterials(List<ContentChange> changes, Lesson before, Lesson after)
        {
            static string Key(Material m) => $"{m.Name}|{m.Url}|{m.Type}";
            var oldKeys = before.Materials.Select(Key).ToHashSet();
            var newKeys = after.Materials.Select(Key).ToHashSet();

            foreach (var m in before.Materials.Where(m => !newKeys.Contains(Key(m))))
                changes.Add(new ContentChange(ChangeKind.Removed, "Material", m.MaterialID, m.Name, after.Title, Array.Empty<string>()));
            foreach (var m in after.Materials.Where(m => !oldKeys.Contains(Key(m))))
                changes.Add(new ContentChange(ChangeKind.Added, "Material", m.MaterialID, m.Name, after.Title, Array.Empty<string>()));
        }

        private static void CompareAssignments(List<ContentChange> changes, Lesson before, Lesson after)
        {
            static string Key(Assignment a) => $"{a.Title}|{a.Description}|{a.MaxScore}|{a.DueDays}";
            var oldKeys = before.Assignments.Select(Key).ToHashSet();
            var newKeys = after.Assignments.Select(Key).ToHashSet();

            foreach (var a in before.Assignments.Where(a => !newKeys.Contains(Key(a))))
                changes.Add(new ContentChange(ChangeKind.Removed, "Assignment", a.AssignmentID, a.Title, after.Title, Array.Empty<string>()));
            foreach (var a in after.Assignments.Where(a => !oldKeys.Contains(Key(a))))
                changes.Add(new ContentChange(ChangeKind.Added, "Assignment", a.AssignmentID, a.Title, after.Title, Array.Empty<string>()));
        }
    }
}
