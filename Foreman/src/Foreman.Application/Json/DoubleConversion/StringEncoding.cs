// From Utf8Json Internal/StringEncoding.cs (https://github.com/neuecc/Utf8Json, commit 42a0067), Copyright (c) 2017 Yoshifumi Kawai,
// MIT License (THIRD-PARTY-NOTICES.md at the repository root). Only the part the DoubleConversion code calls.
using System.Text;

namespace Foreman.Application.Json.DoubleConversion;

internal static class StringEncoding
{
    public static readonly Encoding UTF8 = new UTF8Encoding(false);
}
