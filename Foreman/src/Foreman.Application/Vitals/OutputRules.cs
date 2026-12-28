using System;

namespace Foreman.Application.Vitals;

/// <summary>When a machine's output buffer stops it, as the game decides it.</summary>
public static class OutputRules
{
    /// <summary>
    /// Full when the next batch does not fit: the game starts a recipe only when all its outputs fit, so a machine
    /// stops before the buffer reaches its capacity. A buffer with no capacity is never full.
    /// </summary>
    public static bool IsFull(int capacity, int quantity, int perBatch) =>
        capacity > 0 && capacity - quantity < Math.Max(1, perBatch);
}
