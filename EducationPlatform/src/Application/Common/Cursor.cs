using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Application.Common
{
    /// <summary>
    /// A position in a list ordered by (time, id) descending. Clients get it as an opaque string and send it back to
    /// continue: unlike a page number it cannot skip or repeat a row when rows are added or removed between requests.
    /// </summary>
    public readonly record struct Cursor(DateTime At, Guid Id)
    {
        public string Encode() =>
            Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{At.Ticks.ToString(CultureInfo.InvariantCulture)}.{Id:N}"));

        public static bool TryDecode(string? value, out Cursor cursor)
        {
            cursor = default;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            try
            {
                var text = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value));
                var parts = text.Split('.');

                if (parts.Length == 2
                    && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                    && ticks <= DateTime.MaxValue.Ticks
                    && Guid.TryParseExact(parts[1], "N", out var id))
                {
                    cursor = new Cursor(new DateTime(ticks, DateTimeKind.Utc), id);
                    return true;
                }
            }
            catch (FormatException)
            {
                // Not base64url: handled as an invalid cursor below
            }

            return false;
        }
    }

    /// <summary>One page of a list read with a cursor. <see cref="NextCursor"/> is null when there is nothing more.</summary>
    public class CursorPage<T>
    {
        public IReadOnlyCollection<T> Items { get; init; } = new List<T>().AsReadOnly();

        /// <summary>Send this as <c>cursor</c> to get the next page; null on the last page.</summary>
        public string? NextCursor { get; init; }

        public bool HasMore => NextCursor != null;
    }
}
