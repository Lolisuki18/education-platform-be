namespace Domain.OrderManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum OrderStatus
    {
        Created = 1,
        Pending = 2,
        Cancelled = 3,
    }
}

