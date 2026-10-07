namespace Domain.EnrollmentManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum EnrollmentStatus
    {
        Active = 1,
        Completed = 2,
        Revoked = 3
    }
}

