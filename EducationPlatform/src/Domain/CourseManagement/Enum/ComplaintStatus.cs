namespace Domain.CourseManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum ComplaintStatus
    {
        Pending = 1,
        Approved = 2,
        Rejected = 3
    }
}


