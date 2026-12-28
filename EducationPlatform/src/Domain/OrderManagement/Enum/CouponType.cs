namespace Domain.OrderManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum CouponType
    {
        Compensation = 1,
        Marketing = 2,
        /// <summary>Made by the teacher of a course for that course; the discount comes out of the teacher's share.</summary>
        Teacher = 3
    }
}
