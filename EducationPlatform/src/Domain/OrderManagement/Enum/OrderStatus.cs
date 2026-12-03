namespace Domain.OrderManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum OrderStatus
    {
        /// <summary>Awaiting payment (a payment link was issued and has not been paid or cancelled yet).</summary>
        Created = 1,

        /// <summary>The student has PAID (the name is historical: it is part of the public API, so it is kept). See <c>Order.IsPaid</c>.</summary>
        Pending = 2,

        /// <summary>Not paid in time, or abandoned. A payment that still arrives later reactivates the order.</summary>
        Cancelled = 3,
    }
}

