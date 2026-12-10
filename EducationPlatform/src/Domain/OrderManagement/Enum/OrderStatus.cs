namespace Domain.OrderManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum OrderStatus
    {
        /// <summary>Awaiting payment (a payment link was issued and has not been paid or cancelled yet).</summary>
        Created = 1,

        /// <summary>
        /// The student has PAID. API v1 clients know this state as "Pending" (a historical name), so that is still what
        /// it is written as in JSON; API v2 says "Paid". The stored value (2) never changed. See <c>Order.IsPaid</c>.
        /// </summary>
        [System.Text.Json.Serialization.JsonStringEnumMemberName("Pending")]
        Paid = 2,

        /// <summary>Not paid in time, or abandoned. A payment that still arrives later reactivates the order.</summary>
        Cancelled = 3,

        /// <summary>The money was returned to the student after a refund request was approved. It no longer counts as revenue.</summary>
        Refunded = 4,
    }
}
