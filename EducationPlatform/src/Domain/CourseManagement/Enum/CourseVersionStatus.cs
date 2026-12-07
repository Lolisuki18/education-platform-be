namespace Domain.CourseManagement.Enum
{
    /// <summary>
    /// Where one version of the content of a course stands. The first three share their numbers with
    /// <see cref="CourseStatus"/>, which is what a course looked like before it had versions.
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum CourseVersionStatus
    {
        InReview = 1,
        Rejected = 2,

        /// <summary>The version new students get. A course has at most one.</summary>
        Published = 3,

        /// <summary>Being edited by the teacher, not yet submitted.</summary>
        Draft = 4,

        /// <summary>Replaced by a newer published version. Students who enrolled on it keep learning from it.</summary>
        Superseded = 5
    }
}
