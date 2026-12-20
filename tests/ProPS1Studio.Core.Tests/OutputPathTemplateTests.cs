using NUnit.Framework;
using ProPS1Studio.Core.Settings;

namespace ProPS1Studio.Core.Tests;

[TestFixture]
public class OutputPathTemplateTests
{
    [Test]
    public void Expand_Default_KeepsInputDirectory()
    {
        var input = Path.Combine(Path.GetTempPath(), "scripts", "deploy.ps1");
        var output = OutputPathTemplate.Expand(OutputPathTemplate.Default, input);

        Assert.That(output, Is.EqualTo(Path.Combine(Path.GetDirectoryName(input)!, "deploy.exe")));
    }

    [Test]
    public void Expand_EmptyTemplate_UsesDefault()
    {
        var input = Path.Combine(Path.GetTempPath(), "deploy.ps1");
        Assert.That(OutputPathTemplate.Expand(null, input), Is.EqualTo(Path.Combine(Path.GetTempPath(), "deploy.exe")));
        Assert.That(OutputPathTemplate.Expand("  ", input), Is.EqualTo(Path.Combine(Path.GetTempPath(), "deploy.exe")));
    }

    [Test]
    public void Expand_SupportsNameAndExtensionTokens()
    {
        var input = Path.Combine(Path.GetTempPath(), "my.script.ps1");
        var output = OutputPathTemplate.Expand("{name}.{ext}.exe", input);

        Assert.That(output, Is.EqualTo(Path.Combine(Path.GetTempPath(), "my.script.ps1.exe")));
    }

    [Test]
    public void Expand_WithoutNameToken_IsUsedAsWritten()
    {
        var input = Path.Combine(Path.GetTempPath(), "deploy.ps1");
        var output = OutputPathTemplate.Expand("build-{date}.exe", input);

        Assert.That(Path.GetFileName(output), Does.StartWith("build-").And.EndWith(".exe"));
        Assert.That(Path.GetFileName(output), Does.Not.Contain("deploy"));
    }

    [Test]
    public void Expand_AbsoluteTemplate_IsNotRebased()
    {
        var input = Path.Combine(Path.GetTempPath(), "deploy.ps1");
        var absolute = Path.Combine(Path.GetTempPath(), "out", "custom.exe");

        Assert.That(OutputPathTemplate.Expand(absolute, input), Is.EqualTo(absolute));
    }
}
