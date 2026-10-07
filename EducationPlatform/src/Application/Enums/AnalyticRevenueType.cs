namespace Application.Enums
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum AnalyticRevenueType
    {
        All, Commission, Teacher
    }
}


