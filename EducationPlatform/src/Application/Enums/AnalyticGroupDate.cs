namespace Application.Enums
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum AnalyticGroupDate
    {
        Day, Month, Year
    }
}


