// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Settings;

/// <summary>
/// Tests for <see cref="ExecutionSettings"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExecutionSettingsTests
{
	[Fact]
	public void Constructor_Defaults_HaveNoPrefixAndNoCap()
	{
		ExecutionSettings settings = new();

		Assert.Empty(settings.CommandPrefix);
		Assert.Null(settings.MaxParallelism);
		Assert.Equal("Debug", settings.Configuration);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(8)]
	public void MaxParallelism_AtLeastOne_IsKept(int cap)
	{
		ExecutionSettings settings = new() { MaxParallelism = cap };

		Assert.Equal(cap, settings.MaxParallelism);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void MaxParallelism_BelowOne_Throws(int cap) => Assert.Throws<ArgumentOutOfRangeException>(() => new ExecutionSettings { MaxParallelism = cap });

	[Fact]
	public void CommandPrefix_SourceArrayChangedLater_KeepsTheValues()
	{
		string[] prefix = ["gate", "run", "--"];
		ExecutionSettings settings = new() { CommandPrefix = prefix };

		prefix[0] = "other";

		Assert.Equal(["gate", "run", "--"], settings.CommandPrefix);
	}

	[Fact]
	public void CommandPrefix_BlankProgram_Throws() => Assert.Throws<ArgumentException>(() => new ExecutionSettings { CommandPrefix = [" ", "run"] });

	[Fact]
	public void CommandPrefix_NullArgument_Throws() => Assert.Throws<ArgumentException>(() => new ExecutionSettings { CommandPrefix = ["gate", null!] });

	[Fact]
	public void CommandPrefix_EmptyArgumentAfterProgram_IsKept()
	{
		ExecutionSettings settings = new() { CommandPrefix = ["gate", ""] };

		Assert.Equal(["gate", ""], settings.CommandPrefix);
	}

	[Fact]
	public void Configuration_Blank_Throws() => Assert.Throws<ArgumentException>(() => new ExecutionSettings { Configuration = " " });
}
