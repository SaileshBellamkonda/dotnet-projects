// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Berth.Tests.Unit.Configurations;

/// <summary>Verifies what of a command is hidden in the log.</summary>
public sealed class LogMaskTest
{
	/// <summary>The value of a named option is hidden, however it is given, and the rest is kept.</summary>
	/// <param name="command">The arguments of the command, separated by <c>|</c>.</param>
	/// <param name="logged">The line that is logged.</param>
	[Theory]
	[InlineData("sqlcmd|-U|sa|-P|s3cret|-Q|SELECT 1;", "sqlcmd -U sa -P *** -Q \"SELECT 1;\"")]
	[InlineData("mongosh|--password|two words|--quiet", "mongosh --password *** --quiet")]
	[InlineData("tool|--password=s3cret", "tool --password=***")]
	[InlineData("tool|--password|a\"b\\c", "tool --password ***")]
	[InlineData("/bin/sh|-c|tool -P s3cret && done", "/bin/sh -c \"tool -P *** && done\"")]
	[InlineData("tool|--no-P|kept|-Port|kept", "tool --no-P kept -Port kept")]
	public void ApplyHidesTheValueOfAnOption(string command, string logged)
	{
		ArgumentNullException.ThrowIfNull(command);

		string line = LogMask.Apply(command.Split('|'), [LogMask.ValueOf("-P", "--password")]);

		Assert.Equal(logged, line);
	}

	/// <summary>Without a pattern a command is logged as it is.</summary>
	[Fact]
	public void ApplyWithoutAPatternKeepsTheCommand() =>
		Assert.Equal("redis-cli ping", LogMask.Apply(["redis-cli", "ping"], []));

	/// <summary>A line that cannot be searched in time is not shown at all.</summary>
	[Fact]
	public void ApplyShowsNothingWhenAPatternRunsOutOfTime()
	{
		Regex slow = new("(a+)+$", RegexOptions.None, TimeSpan.FromMilliseconds(1));

		Assert.Equal("***", LogMask.Apply([new string('a', 40) + "!"], [slow]));
	}

	/// <summary>The patterns of a builder add up and stay out of the hash that finds a container to reuse.</summary>
	[Fact]
	public void ConfigurationKeepsEveryPatternOutOfTheReuseHash()
	{
		Regex first = LogMask.ValueOf("-a");
		Regex second = LogMask.ValueOf("-b");

		ContainerConfiguration combined = new(new ContainerConfiguration(logMasks: [first]), new ContainerConfiguration(logMasks: [second]));

		Assert.Equal([first, second], combined.LogMasks);
		Assert.Equal(new ContainerConfiguration().GetReuseHash(), new ContainerConfiguration(logMasks: [first]).GetReuseHash());
	}
}
