using Domain.CourseManagement.ValueObject;
using Domain.EnrollmentManagement.ValueObject;

namespace Application.Results
{
    public class ContentChangeDTO
    {
        public ChangeKind Kind { get; set; }

        /// <summary>Course, Chapter, Lesson, Quiz, Material or Assignment.</summary>
        public string Type { get; set; } = string.Empty;
        public Guid ID { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Path { get; set; }
        public List<string> Details { get; set; } = new();
    }

    public class CourseVersionDiffDTO
    {
        public Guid? FromVersionID { get; set; }
        public Guid ToVersionID { get; set; }
        public int Added { get; set; }
        public int Removed { get; set; }
        public int Changed { get; set; }
        public List<ContentChangeDTO> Changes { get; set; } = new();

        public static CourseVersionDiffDTO From(CourseVersionDiff diff) => new()
        {
            FromVersionID = diff.FromVersionID,
            ToVersionID = diff.ToVersionID,
            Added = diff.Added,
            Removed = diff.Removed,
            Changed = diff.Changed,
            Changes = diff.Changes.Select(c => new ContentChangeDTO
            {
                Kind = c.Kind,
                Type = c.Type,
                ID = c.ID,
                Title = c.Title,
                Path = c.Path,
                Details = c.Details.ToList()
            }).ToList()
        };
    }

    public class UpgradeLessonDTO
    {
        public Guid LessonID { get; set; }
        public string Title { get; set; } = string.Empty;
        public bool WasCompleted { get; set; }
    }

    public class UpgradePreviewDTO
    {
        public Guid FromVersionID { get; set; }
        public Guid ToVersionID { get; set; }
        public decimal CurrentCompletionRate { get; set; }
        public decimal ProjectedCompletionRate { get; set; }
        public int KeptCompletedLessons { get; set; }
        public List<UpgradeLessonDTO> RemovedLessons { get; set; } = new();
        public List<UpgradeLessonDTO> NewLessons { get; set; } = new();
        public List<UpgradeLessonDTO> LessonsToRedo { get; set; } = new();

        public static UpgradePreviewDTO From(UpgradePreview p)
        {
            static List<UpgradeLessonDTO> Map(IEnumerable<UpgradeLesson> lessons) =>
                lessons.Select(l => new UpgradeLessonDTO { LessonID = l.LessonID, Title = l.Title, WasCompleted = l.WasCompleted }).ToList();

            return new UpgradePreviewDTO
            {
                FromVersionID = p.FromVersionID,
                ToVersionID = p.ToVersionID,
                CurrentCompletionRate = p.CurrentCompletionRate,
                ProjectedCompletionRate = p.ProjectedCompletionRate,
                KeptCompletedLessons = p.KeptCompletedLessons,
                RemovedLessons = Map(p.RemovedLessons),
                NewLessons = Map(p.NewLessons),
                LessonsToRedo = Map(p.LessonsToRedo)
            };
        }
    }
}
