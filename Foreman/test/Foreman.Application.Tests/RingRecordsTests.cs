using Foreman.Application.Records;
using Xunit;

namespace Foreman.Application.Tests;

public class RingRecordsTests
{
    [Fact]
    public void NewestLastWhenNothingWraps()
    {
        int[] buffer = { 1, 2, 3, 4, 0, 0 };

        Assert.Equal(new[] { 2, 3, 4 }, RingRecords.OldestFirst(buffer, newestIndex: 3, count: 3));
    }

    [Fact]
    public void WrapsRoundTheEnd()
    {
        // 5 and 6 were written last, after the buffer wrapped: 3, 4 are older.
        int[] buffer = { 5, 6, 3, 4 };

        Assert.Equal(new[] { 3, 4, 5, 6 }, RingRecords.OldestFirst(buffer, newestIndex: 1, count: 4));
    }

    [Fact]
    public void OnlyTheFullRecords()
    {
        int[] buffer = { 7, 0, 0, 0 };

        Assert.Equal(new[] { 7 }, RingRecords.OldestFirst(buffer, newestIndex: 0, count: 1));
        Assert.Empty(RingRecords.OldestFirst(buffer, newestIndex: 0, count: 0));
    }

    [Fact]
    public void NeverMoreThanTheBufferHolds()
    {
        int[] buffer = { 1, 2 };

        Assert.Equal(new[] { 2, 1 }, RingRecords.OldestFirst(buffer, newestIndex: 0, count: 5));
    }
}
