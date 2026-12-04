// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.Runtime.Versioning;

using FluentAssertions;

using KubeOps.Cli.Transpilation;

using Spectre.Console.Testing;

namespace KubeOps.Cli.Test.Transpilation;

[Trait(TestTrait.Category, TestCategory.UnitTest)]
[Trait(TestTrait.Area, TestArea.Cli)]
public sealed class AssemblyLoaderTargetFrameworkTest
{
    // The test operator targets net10.0 and net11.0.
    [Theory]
    [InlineData(null, ".NETCoreApp,Version=v11.0")]
    [InlineData("latest", ".NETCoreApp,Version=v11.0")]
    [InlineData("net10.0", ".NETCoreApp,Version=v10.0")]
    [InlineData("net11.0", ".NETCoreApp,Version=v11.0")]
    public async Task Should_Load_The_Given_Or_Newest_Target_Framework_Of_A_Project(
        string? targetFramework,
        string expected)
    {
        using var parser = await AssemblyLoader.ForProject(
            new TestConsole(),
            new FileInfo(CliTestOperator.ProjectPath),
            targetFramework);

        parser.GetAssemblies()
            .Single(assembly => assembly.GetName().Name == "KubeOps.Cli.Test.Operator")
            .GetCustomAttributesData()
            .Single(attribute => attribute.AttributeType.Name == nameof(TargetFrameworkAttribute))
            .ConstructorArguments[0].Value.Should().Be(expected);
    }

    [Fact]
    public async Task Should_Reject_A_Target_Framework_The_Project_Does_Not_Target()
    {
        var act = () => AssemblyLoader.ForProject(
            new TestConsole(),
            new FileInfo(CliTestOperator.ProjectPath),
            "net9.0");

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*does not target*net9.0*");
    }
}
