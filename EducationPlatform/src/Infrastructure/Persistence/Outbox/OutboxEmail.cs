namespace Infrastructure.Persistence.Outbox
{
    /// <summary>
    /// An e-mail waiting to be sent. It is written to the database first and sent by a background service, so a
    /// restart, a crash or a broken SMTP server never loses it: it is simply tried again.
    /// </summary>
    public class OutboxEmail
    {
        public const int MaxAttempts = 8;

        public Guid Id { get; set; }
        public string ToAddress { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        /// <summary>The earliest moment the next delivery attempt may happen.</summary>
        public DateTime NextAttemptAt { get; set; }

        public int Attempts { get; set; }
        public DateTime? SentAt { get; set; }

        /// <summary>Set when every attempt failed: the message is kept for inspection and never retried.</summary>
        public DateTime? FailedAt { get; set; }

        public string? LastError { get; set; }

        /// <summary>Waiting time before the next attempt after <paramref name="attempts"/> failures.</summary>
        public static TimeSpan BackoffAfter(int attempts) => attempts switch
        {
            <= 1 => TimeSpan.FromSeconds(5),
            2 => TimeSpan.FromSeconds(30),
            3 => TimeSpan.FromMinutes(2),
            4 => TimeSpan.FromMinutes(10),
            5 => TimeSpan.FromMinutes(30),
            _ => TimeSpan.FromHours(2)
        };
    }
}
