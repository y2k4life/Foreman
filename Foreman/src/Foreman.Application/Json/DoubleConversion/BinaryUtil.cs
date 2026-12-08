// From Utf8Json Internal/BinaryUtil.cs (https://github.com/neuecc/Utf8Json, commit 42a0067), Copyright (c) 2017 Yoshifumi Kawai,
// MIT License (THIRD-PARTY-NOTICES.md at the repository root). Only the part the DoubleConversion code calls.
using System;

namespace Foreman.Application.Json.DoubleConversion;

internal static class BinaryUtil
{
    public static void EnsureCapacity(ref byte[] bytes, int offset, int appendLength)
    {
        int needed = offset + appendLength;
        if (bytes.Length < needed)
        {
            Array.Resize(ref bytes, Math.Max(needed, bytes.Length * 2));
        }
    }
}
