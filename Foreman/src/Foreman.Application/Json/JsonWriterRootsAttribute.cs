using System;

namespace Foreman.Application.Json;

/// <summary>
/// Put on a <c>static partial class</c>: the source generator (<c>Foreman.Application.JsonGenerator</c>) adds to it a
/// <c>Write(JsonByteWriter, T)</c> method for each type named here and every class, enum and derived class they reach,
/// plus <c>TryWrite(JsonByteWriter, object)</c> for the roots.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
internal sealed class JsonWriterRootsAttribute : Attribute
{
    public JsonWriterRootsAttribute(params Type[] roots)
    {
        Roots = roots;
    }

    public Type[] Roots { get; }
}
