using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Infrastructure.Persistence
{
    /// <summary>
    /// Every date in the database is a UTC moment (<c>timestamp with time zone</c>). This makes sure the value is
    /// always handed over as UTC and always comes back flagged as UTC, whatever time zone the server runs in.
    /// Without it a server outside UTC reads local-kind values and every comparison with <c>DateTime.UtcNow</c> is off
    /// by the offset (tokens issued "before" a password change, expired codes, ...).
    /// </summary>
    public sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(value => ToUtc(value), value => ToUtc(value))
        {
        }

        internal static DateTime ToUtc(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }

    public sealed class NullableUtcDateTimeConverter : ValueConverter<DateTime?, DateTime?>
    {
        public NullableUtcDateTimeConverter()
            : base(value => value.HasValue ? UtcDateTimeConverter.ToUtc(value.Value) : value,
                   value => value.HasValue ? UtcDateTimeConverter.ToUtc(value.Value) : value)
        {
        }
    }
}
