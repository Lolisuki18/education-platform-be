namespace Domain.CourseManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum CourseStatus
    {
        InReview = 1,
        Rejected = 2,
        Published = 3
    }
}

