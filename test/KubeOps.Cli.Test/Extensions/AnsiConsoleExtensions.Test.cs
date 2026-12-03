// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information.

using System.CommandLine;

using FluentAssertions;

using KubeOps.Cli.Extensions;

using Spectre.Console;
using Spectre.Console.Testing;

namespace KubeOps.Cli.Test.Extensions;

[Trait(TestTrait.Category, TestCategory.UnitTest)]
[Trait(TestTrait.Area, TestArea.Cli)]
public sealed class AnsiConsoleExtensionsTest
{
    [Fact]
    public void No_Ansi_Should_Disable_Ansi_And_Colors_Of_The_Given_Console_Only()
    {
        var console = CreateConsoleWithAnsi();

        // The global console is replaced by one with ANSI, so a change to it is visible whatever the
        // environment's console supports. No other test uses the global console.
        var global = CreateConsoleWithAnsi();
        var original = AnsiConsole.Console;
        AnsiConsole.Console = global;
        try
        {
            console.ApplyOptions(Parse("--no-ansi"));
        }
        finally
        {
            AnsiConsole.Console = original;
        }

        console.Profile.Capabilities.Ansi.Should().BeFalse();
        console.Profile.Capabilities.ColorSystem.Should().Be(ColorSystem.NoColors);
        global.Profile.Capabilities.Ansi.Should().BeTrue();
        global.Profile.Capabilities.ColorSystem.Should().Be(ColorSystem.TrueColor);
    }

    [Fact]
    public void Without_No_Ansi_Should_Leave_The_Given_Console_Unchanged()
    {
        var console = CreateConsoleWithAnsi();

        console.ApplyOptions(Parse());

        console.Profile.Capabilities.Ansi.Should().BeTrue();
        console.Profile.Capabilities.ColorSystem.Should().Be(ColorSystem.TrueColor);
    }

    private static TestConsole CreateConsoleWithAnsi()
    {
        var console = new TestConsole();
        console.Profile.Capabilities.Ansi = true;
        console.Profile.Capabilities.ColorSystem = ColorSystem.TrueColor;
        return console;
    }

    private static ParseResult Parse(params string[] args)
        => new RootCommand { Options.NoAnsi }.Parse(args);
}
