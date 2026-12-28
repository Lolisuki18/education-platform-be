using Domain.CourseManagement.Enum;
using Domain.Exceptions;

namespace Domain.CourseManagement.Entity
{
    public class Lesson
    {
        #region Attributes
        private readonly List<Quiz> quizzes = new();
        private readonly List<Material> materials = new();
        private readonly List<Assignment> assignments = new();
        #endregion

        #region Properties
        public Guid LessonID { get; private set; }

        /// <summary>The lesson of the previous version this one was copied from, when it was copied.</summary>
        public Guid? SourceLessonID { get; private set; }
        public string Title { get; private set; }
        public string Objectives { get; private set; }
        public string Description { get; private set; }
        public string VideoUrl { get; private set; }
        public int Order { get; private set; }

        /// <summary>Anybody, buyer or not, may watch this lesson's video.</summary>
        public bool IsPreview { get; private set; }

        public Guid ChapterID { get; private set; }

        public IReadOnlyCollection<Quiz> Quizzes
        {
            get { return quizzes.AsReadOnly(); }
        }

        public IReadOnlyCollection<Material> Materials
        {
            get { return materials.AsReadOnly(); }
        }

        public IReadOnlyCollection<Assignment> Assignments
        {
            get { return assignments.AsReadOnly(); }
        }
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected Lesson() { }
#pragma warning restore CS8618

        public Lesson(
            Guid lessonId,
            string title,
            string objectives,
            string description,
            string videoUrl,
            int order,
            Guid chapterId)
        {
            if (lessonId == Guid.Empty)
                throw new DomainException(
                    "Lesson ID cannot be empty");

            if (chapterId == Guid.Empty)
                throw new DomainException(
                    "Chapter ID cannot be empty");

            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException(
                    "Lesson title is required");

            if (string.IsNullOrWhiteSpace(objectives))
                throw new DomainException(
                    "Lesson objectives is required");

            if (string.IsNullOrWhiteSpace(videoUrl))
                throw new DomainException(
                    "Lesson video URL is required");

            if (!Domain.Common.SafeUrl.IsSafe(videoUrl))
                throw new DomainException(
                    "Lesson video URL must be a storage path or an https URL");

            if (order <= 0)
                throw new DomainException(
                    "Lesson order must be greater than zero");

            LessonID = lessonId;
            Title = title.Trim();
            Objectives = objectives.Trim();
            Description = description.Trim();
            VideoUrl = videoUrl.Trim();
            Order = order;
            ChapterID = chapterId;
        }

        #region Methods
        public void Update(string title, string objectives, string description, string videoUrl)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Lesson title is required");

            if (string.IsNullOrWhiteSpace(objectives))
                throw new DomainException("Lesson objectives is required");

            if (string.IsNullOrWhiteSpace(videoUrl))
                throw new DomainException("Lesson video URL is required");

            if (!Domain.Common.SafeUrl.IsSafe(videoUrl))
                throw new DomainException("Lesson video URL must be a storage path or an https URL");

            Title = title.Trim();
            Objectives = objectives.Trim();
            Description = description?.Trim() ?? string.Empty;
            VideoUrl = videoUrl.Trim();
        }

        internal void SetOrder(int order) => Order = order;

        internal void SetPreview(bool isPreview) => IsPreview = isPreview;

        public Quiz? FindQuiz(Guid quizId) => quizzes.FirstOrDefault(q => q.QuizID == quizId);

        public Material? FindMaterial(Guid materialId) => materials.FirstOrDefault(m => m.MaterialID == materialId);

        public Assignment? FindAssignment(Guid assignmentId) => assignments.FirstOrDefault(a => a.AssignmentID == assignmentId);

        public bool RemoveQuiz(Guid quizId) => quizzes.RemoveAll(q => q.QuizID == quizId) > 0;

        public bool RemoveMaterial(Guid materialId) => materials.RemoveAll(m => m.MaterialID == materialId) > 0;

        public bool RemoveAssignment(Guid assignmentId) => assignments.RemoveAll(a => a.AssignmentID == assignmentId) > 0;

        /// <summary>A copy for the chapter of a new version, with its quizzes, materials and assignments.</summary>
        internal Lesson CloneFor(Guid chapterId)
        {
            var copy = new Lesson(Guid.NewGuid(), Title, Objectives, Description, VideoUrl, Order, chapterId) { SourceLessonID = SourceLessonID ?? LessonID, IsPreview = IsPreview };
            copy.quizzes.AddRange(quizzes.Select(q => q.CloneFor(copy.LessonID)));
            copy.materials.AddRange(materials.Select(m => m.CloneFor(copy.LessonID)));
            copy.assignments.AddRange(assignments.Select(a => a.CloneFor(copy.LessonID)));
            return copy;
        }

        public Quiz AddQuiz(string question, string? note)
        {
            var quiz = new Quiz(Guid.NewGuid(), question, note, LessonID);
            quizzes.Add(quiz);
            return quiz;
        }

        public Material AddMaterial(string name, string description, string url, MaterialType type)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new DomainException("Material name is required");

            if (string.IsNullOrWhiteSpace(url))
                throw new DomainException("Material URL is required");

            var material = new Material(Guid.NewGuid(), name.Trim(), description.Trim(), url.Trim(), type, LessonID);
            materials.Add(material);
            return material;
        }

        public Assignment AddAssignment(string title, string description, int maxScore, int? dueDays = null)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Assignment title is required");

            if (maxScore <= 0)
                throw new DomainException("Assignment max score must be greater than zero");

            var assignment = new Assignment(Guid.NewGuid(), title.Trim(), description?.Trim() ?? "", maxScore, LessonID);
            assignment.SetDueDays(dueDays);
            assignments.Add(assignment);
            return assignment;
        }
        #endregion
    }
}

