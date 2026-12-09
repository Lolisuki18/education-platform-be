using Domain.CourseManagement.Enum;

namespace Domain.CourseManagement.Entity
{
    public class Material
    {
        #region Attributes
        #endregion

        #region Properties
        public Guid MaterialID { get; private set; }
        public string Name { get; private set; }
        public string Description { get; private set; }
        public string Url { get; private set; }
        public MaterialType Type { get; private set; }

        public Guid LessonID { get; private set; }
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected Material() { }
#pragma warning restore CS8618

        internal void Update(string name, string description, string url, MaterialType type)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new Domain.Exceptions.DomainException("Material name is required");

            if (string.IsNullOrWhiteSpace(url))
                throw new Domain.Exceptions.DomainException("Material URL is required");

            if (!Domain.Common.SafeUrl.IsSafe(url))
                throw new Domain.Exceptions.DomainException("Material URL must be a storage path or an https URL");

            Name = name.Trim();
            Description = description?.Trim() ?? string.Empty;
            Url = url.Trim();
            Type = type;
        }

        internal Material CloneFor(Guid lessonId) => new(Guid.NewGuid(), Name, Description, Url, Type, lessonId);

        public Material(
            Guid materialId,
            string name,
            string description,
            string url,
            MaterialType type,
            Guid lessonId)
        {
            if (!Domain.Common.SafeUrl.IsSafe(url))
                throw new Domain.Exceptions.DomainException(
                    "Material URL must be a storage path or an https URL");

            MaterialID = materialId;
            Name = name;
            Description = description;
            Url = url.Trim();
            Type = type;
            LessonID = lessonId;
        }

        #region Methods
        #endregion
    }
}

