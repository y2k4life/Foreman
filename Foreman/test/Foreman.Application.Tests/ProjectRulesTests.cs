using System.Reflection;
using Foreman.Application.Domain;

namespace Foreman.Application.Tests;

/// <summary>
/// Foreman.Application is shared by the mod (net48 on the game's Mono) and the advisor (net10.0), and CI must be able
/// to build and test it without the game. So it may reference nothing but netstandard: no game DLLs, no Newtonsoft.
/// </summary>
public class ProjectRulesTests
{
    private static readonly Assembly s_application = typeof(Productivity).Assembly;

    [Fact]
    public void ReferencesOnlyNetStandard()
    {
        string[] references = s_application.GetReferencedAssemblies().Select(x => x.Name ?? "").ToArray();

        Assert.Equal(["netstandard"], references);
    }

    [Fact]
    public void TargetsNetStandard20()
    {
        string? framework = s_application
            .GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>()?.FrameworkName;

        Assert.Equal(".NETStandard,Version=v2.0", framework);
    }
}
