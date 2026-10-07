namespace Domain.OrderManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum CouponType
    {
        Compensation = 1,
        Marketing = 2
    }
}
