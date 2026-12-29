using System;
using System.Collections.Generic;

namespace Foreman.Application.Records;

/// <summary>
/// Reads the game's fixed-size history buffers (a machine keeps its last 12 months and 12 years this way): the newest
/// record sits at an index that moves forward, wrapping around, and only the full records count.
/// </summary>
public static class RingRecords
{
    /// <summary>
    /// The newest <paramref name="count"/> records, oldest first: <paramref name="newestIndex"/> is where the newest
    /// sits, and the ones before it (wrapping round the end) are older.
    /// </summary>
    public static List<T> OldestFirst<T>(IReadOnlyList<T> buffer, int newestIndex, int count)
    {
        if (buffer == null)
        {
            throw new ArgumentNullException(nameof(buffer));
        }

        int length = buffer.Count;
        int take = Math.Max(0, Math.Min(count, length));
        var records = new List<T>(take);
        for (int age = take - 1; age >= 0; age--)
        {
            records.Add(buffer[((newestIndex - age) % length + length) % length]);
        }

        return records;
    }
}
