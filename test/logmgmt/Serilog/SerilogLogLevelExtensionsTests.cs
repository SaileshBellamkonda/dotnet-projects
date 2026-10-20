// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>Proves <see cref="SerilogLogLevelExtensions.ToLogLevel"/> maps each Serilog level to the matching LogMgmt level.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class SerilogLogLevelExtensionsTests
{
	[Theory]
	[InlineData(LogEventLevel.Verbose, LogEntryLevel.Trace)]
	[InlineData(LogEventLevel.Debug, LogEntryLevel.Debug)]
	[InlineData(LogEventLevel.Information, LogEntryLevel.Information)]
	[InlineData(LogEventLevel.Warning, LogEntryLevel.Warning)]
	[InlineData(LogEventLevel.Error, LogEntryLevel.Error)]
	[InlineData(LogEventLevel.Fatal, LogEntryLevel.Critical)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToLogLevel_MapsEachSerilogLevelToTheMatchingLogMgmtLevel(LogEventLevel serilogLevel, LogEntryLevel expected)
	{
		Assert.Equal(expected, serilogLevel.ToLogLevel());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToLogLevel_MapsEverySerilogLevelToAStoredLevel()
	{
		foreach (LogEventLevel level in System.Enum.GetValues<LogEventLevel>())
		{
			Assert.NotEqual(LogEntryLevel.None, level.ToLogLevel());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ToLogLevel_WithAnUndefinedLevel_Throws()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => ((LogEventLevel)99).ToLogLevel());
	}
}
