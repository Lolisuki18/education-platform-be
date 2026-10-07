namespace Domain.IdentityManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum Role
    {
        Student = 1,
        Teacher = 2,
        Admin = 3
    }
}

