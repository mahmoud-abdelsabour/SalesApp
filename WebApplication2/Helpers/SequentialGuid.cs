using System;

namespace WebApplication2.Helpers
{
    /// <summary>
    /// GUIDs that increase over time in SQL Server's sort order, so new rows are appended to the
    /// index instead of splitting random pages. SQL Server compares the last 6 bytes first, so the
    /// timestamp goes there; the other 10 bytes stay random.
    /// </summary>
    public static class SequentialGuid
    {
        private static readonly object Sync = new object();
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static long last;

        public static Guid NewGuid()
        {
            long value;
            lock (Sync)
            {
                // milliseconds, with room for 64 ids inside the same millisecond; never goes backwards
                value = (long)(DateTime.UtcNow - Epoch).TotalMilliseconds << 6;
                if (value <= last)
                    value = last + 1;
                last = value;
            }

            var bytes = Guid.NewGuid().ToByteArray();
            for (int i = 0; i < 6; i++)
                bytes[15 - i] = (byte)(value >> (8 * i));

            return new Guid(bytes);
        }
    }
}
