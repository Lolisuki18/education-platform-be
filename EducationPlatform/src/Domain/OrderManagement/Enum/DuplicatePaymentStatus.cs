namespace Domain.OrderManagement.Enum
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum DuplicatePaymentStatus
    {
        /// <summary>The money was taken twice and nobody has dealt with it yet.</summary>
        Open = 1,

        /// <summary>An administrator returned the money to the student (outside the system) and recorded the reference.</summary>
        Refunded = 2,

        /// <summary>An administrator decided no refund is due (e.g. the student asked to keep it as credit, or it was a mistake in detection).</summary>
        Dismissed = 3,
    }
}
