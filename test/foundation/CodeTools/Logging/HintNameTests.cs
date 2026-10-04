// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of the file names the generated sources get: they are unique even when the types differ only in letter case, which C# allows
/// and Roslyn does not (it compares hint names without regard to case).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HintNameTests
{
	/// <summary>
	/// Two types whose names differ only in case each get their own file, and the output compiles.
	/// </summary>
	[Fact]
	public void Generate_TypesThatDifferOnlyInCase_GetDistinctFileNames()
	{
		// Arrange
		string source = LogSource.Wrap("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Lower {Value}.")]
				public static partial void Write(ILogger logger, int value);
			}

			public static partial class LOG
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Upper {Value}.")]
				public static partial void Write(ILogger logger, int value);
			}
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(2, run.GeneratedSources.Count);
		Assert.Equal(2, run.GeneratedSources.Keys.Select(name => name.ToUpperInvariant()).Distinct().Count());
		Assert.Equal(["LOG.LocalizedLog.g.cs", "Log.1.LocalizedLog.g.cs"], run.GeneratedSources.Keys.OrderBy(name => name, StringComparer.Ordinal));
	}

	/// <summary>
	/// The names do not depend on the order the compiler hands the files over in.
	/// </summary>
	[Fact]
	public void Generate_TypesThatDifferOnlyInCase_AreNamedTheSameInEitherOrder()
	{
		// Arrange
		(string Path, string Text) lower = ("/src/Lower.cs", LogSource.Wrap("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Lower {Value}.")]
				public static partial void Write(ILogger logger, int value);
			}
			"""));
		(string Path, string Text) upper = ("/src/Upper.cs", LogSource.Wrap("""
			public static partial class LOG
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Upper {Value}.")]
				public static partial void Write(ILogger logger, int value);
			}
			"""));

		// Act
		GeneratorRun forward = GeneratorHarness.RunFiles([lower, upper], []);
		GeneratorRun backward = GeneratorHarness.RunFiles([upper, lower], []);

		// Assert
		Assert.Equal(forward.GeneratedSources.OrderBy(pair => pair.Key, StringComparer.Ordinal), backward.GeneratedSources.OrderBy(pair => pair.Key, StringComparer.Ordinal));
	}
}
