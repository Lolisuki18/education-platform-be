namespace Domain.CourseManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum MaterialType
    {
        Pdf,
        Document,
        Slide,
        Image,
        ExternalLink
    }
}

