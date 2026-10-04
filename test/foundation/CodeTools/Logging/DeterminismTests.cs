// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests that the generated source depends on the content of the input and nothing else: not on the order in which the compiler
/// hands over syntax trees and additional files, not on the paths of the files, and not on the run.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeterminismTests
{
	private static readonly (string Path, string Text)[] _sources =
	[
		("/src/A/Log.Part1.cs", LogSource.Wrap("""
			namespace Company
			{
				public static partial class Log
				{
					[LocalizedLoggerMessage(LogLevel.Information, "Alpha {Value}.")]
					public static partial void Alpha(ILogger logger, int value);

					[LocalizedLoggerMessage(LogLevel.Warning, "Bravo {Name}.")]
					public static partial void Bravo(ILogger logger, string name);
				}
			}
			""")),
		("/src/B/Log.Part2.cs", LogSource.Wrap("""
			namespace Company
			{
				public static partial class Log
				{
					[LocalizedLoggerMessage(LogLevel.Error, "Charlie {Value:N2}.")]
					public static partial void Charlie(ILogger logger, double value);

					[LocalizedLoggerMessage(LogLevel.Debug, "Delta.")]
					public static partial void Delta(ILogger logger);
				}
			}
			""")),
		("/src/C/Service.cs", LogSource.Wrap("""
			namespace Company
			{
				public sealed partial class Service
				{
					private readonly ILogger _logger;

					public Service(ILogger logger)
					{
						_logger = logger;
					}

					[LocalizedLoggerMessage(LogLevel.Information, "Echo {Name}.")]
					public partial void Echo(string name);

					[LocalizedLoggerMessage(LogLevel.Information, "Foxtrot {Name}.")]
					public partial void Foxtrot(string name, int unused);
				}
			}
			""")),
		("/src/D/Other.cs", LogSource.Wrap("""
			public static partial class Other
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Golf {Value}.")]
				public static partial void Golf(ILogger logger, int value);

				[LocalizedLoggerMessage(LogLevel.Information, "Hotel {Missing}.")]
				public static partial void Hotel(ILogger logger);
			}
			""")),
	];

	private static readonly (string Path, string Text)[] _translations =
	[
		("/src/Resources/LogMessages.de.resx", ResxText.Create(
			("Log.Alpha", "Alfa {Value}."),
			("Log.Charlie", "Charlie {value:N2}."),
			("Service.Echo", "Echo {Name}."),
			("Other.Golf", "Golf {Value}."))),
		("/src/Resources/LogMessages.de-AT.resx", ResxText.Create(
			("Log.Alpha", "Servus {Value}."))),
		("/src/Resources/LogMessages.fr-FR.resx", ResxText.Create(
			("Log.Bravo", "Bonjour {Name}."),
			("Log.Nothing", "Rien."))),
	];

	#region The same input

	/// <summary>
	/// Running the generator twice over the same input writes the same files with the same text.
	/// </summary>
	[Fact]
	public void Run_TwiceOverTheSameInput_ProducesIdenticalOutput()
	{
		// Arrange & Act
		GeneratorRun first = GeneratorHarness.RunFiles(_sources, _translations);
		GeneratorRun second = GeneratorHarness.RunFiles(_sources, _translations);

		// Assert
		Assert.NotEmpty(first.GeneratedSources);
		Assert.Equal(Snapshot(first), Snapshot(second));
		Assert.Equal(Diagnostics(first), Diagnostics(second));
	}

	/// <summary>
	/// The input produces the files and diagnostics this test table says it does, so the other tests compare something real.
	/// </summary>
	[Fact]
	public void Run_TheTestInput_ProducesThreeFilesAndTwoDiagnostics()
	{
		// Arrange & Act
		GeneratorRun run = GeneratorHarness.RunFiles(_sources, _translations);

		// Assert
		List<string> names = [.. run.GeneratedSources.Keys.OrderBy(name => name, StringComparer.Ordinal)];
		Assert.Equal(["Company.Log.LocalizedLog.g.cs", "Company.Service.LocalizedLog.g.cs", "Other.LocalizedLog.g.cs"], names);
		List<string> ids = [.. run.GeneratorDiagnosticIds.OrderBy(id => id, StringComparer.Ordinal)];
		Assert.Equal(["GBLOG013", "GBLOG014"], ids);
		Assert.Contains("__LocalizedLogCultures = new string[] { \"de\", \"de-AT\", \"fr-FR\" }", run.GeneratedSources["Company.Log.LocalizedLog.g.cs"], StringComparison.Ordinal);
	}

	#endregion

	#region The order of the inputs

	/// <summary>
	/// The order of the syntax trees does not change the output.
	/// </summary>
	[Theory]
	[InlineData("3210")]
	[InlineData("1230")]
	[InlineData("2301")]
	[InlineData("1032")]
	[InlineData("0213")]
	public void Run_SyntaxTreesInAnotherOrder_ProducesIdenticalOutput(string order)
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.RunFiles(_sources, _translations);

		// Act
		GeneratorRun reordered = GeneratorHarness.RunFiles(Reorder(_sources, order), _translations);

		// Assert
		Assert.Equal(Snapshot(baseline), Snapshot(reordered));
		Assert.Equal(Diagnostics(baseline), Diagnostics(reordered));
	}

	/// <summary>
	/// The order of the additional files does not change the output.
	/// </summary>
	[Theory]
	[InlineData("210")]
	[InlineData("120")]
	[InlineData("201")]
	[InlineData("102")]
	public void Run_AdditionalFilesInAnotherOrder_ProducesIdenticalOutput(string order)
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.RunFiles(_sources, _translations);

		// Act
		GeneratorRun reordered = GeneratorHarness.RunFiles(_sources, Reorder(_translations, order));

		// Assert
		Assert.Equal(Snapshot(baseline), Snapshot(reordered));
		Assert.Equal(Diagnostics(baseline), Diagnostics(reordered));
	}

	/// <summary>
	/// Reordering both at once does not change the output either.
	/// </summary>
	[Fact]
	public void Run_EverythingInAnotherOrder_ProducesIdenticalOutput()
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.RunFiles(_sources, _translations);

		// Act
		GeneratorRun reordered = GeneratorHarness.RunFiles(Reorder(_sources, "3120"), Reorder(_translations, "201"));

		// Assert
		Assert.Equal(Snapshot(baseline), Snapshot(reordered));
		Assert.Equal(Diagnostics(baseline), Diagnostics(reordered));
	}

	/// <summary>
	/// Overloads that cannot be told apart by their resource key are still numbered the same way whichever file comes first.
	/// </summary>
	[Fact]
	public void Run_AmbiguousOverloadsInTwoFiles_AreNumberedTheSameInEitherOrder()
	{
		// Arrange
		(string Path, string Text) first = ("/src/One.cs", LogSource.Wrap("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "One.")]
				public static partial void Hello(ILogger logger);
			}
			"""));
		(string Path, string Text) second = ("/src/Two.cs", LogSource.Wrap("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Two.")]
				public static partial void Hello(ILogger logger, int v);
			}
			"""));

		// Act
		GeneratorRun forward = GeneratorHarness.RunFiles([first, second], []);
		GeneratorRun backward = GeneratorHarness.RunFiles([second, first], []);

		// Assert
		Assert.Contains("GBLOG025", forward.GeneratorDiagnosticIds);
		Assert.Equal(Snapshot(forward), Snapshot(backward));
		Assert.Equal(Diagnostics(forward), Diagnostics(backward));
	}

	/// <summary>
	/// Overloads that differ only in an <c>in</c> modifier, written in two files, are numbered the same way whichever file comes first.
	/// </summary>
	[Fact]
	public void Run_OverloadsThatDifferOnlyInTheInModifier_AreNumberedTheSameInEitherOrder()
	{
		// Arrange
		(string Path, string Text) byValue = ("/src/One.cs", LogSource.Wrap("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "By value {Value}.")]
				public static partial void Hello(ILogger logger, int value);
			}
			"""));
		(string Path, string Text) byReference = ("/src/Two.cs", LogSource.Wrap("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "By reference {Value}.")]
				public static partial void Hello(ILogger logger, in int value);
			}
			"""));

		// Act
		GeneratorRun forward = GeneratorHarness.RunFiles([byValue, byReference], []);
		GeneratorRun backward = GeneratorHarness.RunFiles([byReference, byValue], []);

		// Assert
		Assert.Equal(Snapshot(forward), Snapshot(backward));
		Assert.Equal(Diagnostics(forward), Diagnostics(backward));
	}

	/// <summary>
	/// Overloads written in one file are numbered by their parameter types, not by the order they are written in, so swapping them
	/// changes nothing in the output; only the positions of the diagnostics follow the text.
	/// </summary>
	[Fact]
	public void Run_OverloadsWrittenInTheOtherOrder_ProduceIdenticalOutput()
	{
		// Arrange
		(string Path, string Text) intFirst = ("/src/Log.cs", LogSource.Wrap("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Int {Value}.")]
				public static partial void Hello(ILogger logger, int value);

				[LocalizedLoggerMessage(LogLevel.Information, "Text {Value}.")]
				public static partial void Hello(ILogger logger, string value);
			}
			"""));
		(string Path, string Text) stringFirst = ("/src/Log.cs", LogSource.Wrap("""
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Text {Value}.")]
				public static partial void Hello(ILogger logger, string value);

				[LocalizedLoggerMessage(LogLevel.Information, "Int {Value}.")]
				public static partial void Hello(ILogger logger, int value);
			}
			"""));

		// Act
		GeneratorRun forward = GeneratorHarness.RunFiles([intFirst], []);
		GeneratorRun backward = GeneratorHarness.RunFiles([stringFirst], []);

		// Assert
		Assert.Equal(Snapshot(forward), Snapshot(backward));
		Assert.Equal(forward.GeneratorDiagnosticIds, backward.GeneratorDiagnosticIds);
	}

	#endregion

	#region Resource files for methods without a message

	/// <summary>
	/// Methods whose text is in resource files, with neutral files, translations, unrelated resource files, a duplicate entry and a
	/// misspelled culture, produce the same output and diagnostics whatever order the additional files come in.
	/// </summary>
	[Theory]
	[InlineData("543210")]
	[InlineData("120345")]
	[InlineData("345012")]
	[InlineData("024135")]
	[InlineData("315240")]
	public void Run_PendingMethodsWithAdditionalFilesInAnotherOrder_ProducesIdenticalOutput(string order)
	{
		// Arrange
		(string Path, string Text)[] files = PendingFiles();
		GeneratorRun baseline = GeneratorHarness.RunFiles(PendingSources(), files);

		// Act
		GeneratorRun reordered = GeneratorHarness.RunFiles(PendingSources(), Reorder(files, order));

		// Assert
		Assert.Equal(Snapshot(baseline), Snapshot(reordered));
		Assert.Equal(Diagnostics(baseline), Diagnostics(reordered));
	}

	/// <summary>
	/// The pending scenario produces what the order tests compare: texts from the first neutral file by path, a translation and
	/// a duplicate and a misspelled culture reported.
	/// </summary>
	[Fact]
	public void Run_PendingScenario_ProducesTheExpectedTextsAndDiagnostics()
	{
		// Arrange & Act
		GeneratorRun run = GeneratorHarness.RunFiles(PendingSources(), PendingFiles());

		// Assert
		List<string> ids = [.. run.GeneratorDiagnosticIds.OrderBy(id => id, StringComparer.Ordinal)];
		Assert.Equal(["GBLOG024", "GBLOG026"], ids);
		string generated = Assert.Single(run.GeneratedSources.Values);
		Assert.Contains("handler.AppendLiteral(\"First \");", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Second", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendLiteral(\"Bye \");", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendLiteral(\"Erstens \");", generated, StringComparison.Ordinal);
		Assert.Contains("__LocalizedLogCultures = new string[] { \"de\" }", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// A pending method renders from its resource file, so the output does not depend on the directory the file is in.
	/// </summary>
	[Fact]
	public void Run_PendingScenarioWithFilesInOtherDirectories_KeepsTheFirstByPathRule()
	{
		// Arrange
		(string Path, string Text)[] files = [.. PendingFiles().Select(file => (file.Path.Replace("/src/", "/other/deeper/", StringComparison.Ordinal), file.Text))];

		// Act
		GeneratorRun relocated = GeneratorHarness.RunFiles(PendingSources(), files);
		GeneratorRun original = GeneratorHarness.RunFiles(PendingSources(), PendingFiles());

		// Assert
		Assert.Equal(Snapshot(original), Snapshot(relocated));
	}

	#endregion

	#region What the output does not depend on

	/// <summary>
	/// Moving the sources to other paths changes neither the file names nor the text of the generated source.
	/// </summary>
	[Fact]
	public void Run_SourcesAtOtherPaths_ProducesIdenticalOutput()
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.RunFiles(_sources, _translations);
		(string Path, string Text)[] moved = [.. _sources.Select((file, index) => ("/elsewhere/deeper/File" + index.ToString(CultureInfo.InvariantCulture) + ".cs", file.Text))];
		(string Path, string Text)[] movedTranslations = [.. _translations.Select(file => ("C:\\projects\\app\\" + CultureNames.GetFileName(file.Path), file.Text))];

		// Act
		GeneratorRun relocated = GeneratorHarness.RunFiles(moved, movedTranslations);

		// Assert
		Assert.Equal(Snapshot(baseline), Snapshot(relocated));
	}

	/// <summary>
	/// The source of a file is the same whichever directory its translation lives in, since only the file name counts.
	/// </summary>
	[Fact]
	public void Run_TranslationsInOtherDirectories_ProducesIdenticalOutput()
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.RunFiles(_sources, _translations);
		(string Path, string Text)[] moved = [.. _translations.Select((file, index) => ("/a" + index.ToString(CultureInfo.InvariantCulture) + "/b/" + CultureNames.GetFileName(file.Path), file.Text))];

		// Act
		GeneratorRun relocated = GeneratorHarness.RunFiles(_sources, moved);

		// Assert
		Assert.Equal(Snapshot(baseline), Snapshot(relocated));
	}

	/// <summary>
	/// A translation file whose culture is written in another case selects the same culture.
	/// </summary>
	[Fact]
	public void Run_CultureNameInAnotherCase_ProducesIdenticalOutput()
	{
		// Arrange
		GeneratorRun baseline = GeneratorHarness.RunFiles(_sources, _translations);
		(string Path, string Text)[] shouted = [.. _translations.Select(file => (file.Path.Replace("LogMessages.", "LOGMESSAGES.", StringComparison.Ordinal).Replace("fr-FR", "FR-fr", StringComparison.Ordinal), file.Text))];

		// Act
		GeneratorRun other = GeneratorHarness.RunFiles(_sources, shouted);

		// Assert
		Assert.Equal(Snapshot(baseline), Snapshot(other));
	}

	#endregion

	private static (string Path, string Text)[] PendingSources()
		=>
		[
			("/src/Pending.cs", LogSource.Wrap("""
				public static partial class Pending
				{
					[LocalizedLoggerMessage(LogLevel.Information)]
					public static partial void Hello(ILogger logger, string name);

					[LocalizedLoggerMessage(LogLevel.Information)]
					public static partial void Bye(ILogger logger, string name);

					[LocalizedLoggerMessage(LogLevel.Information, "Explicit {Name}.")]
					public static partial void Explicit(ILogger logger, string name);
				}
				""")),
		];

	private static (string Path, string Text)[] PendingFiles()
		=>
		[
			("/src/A/Texts.resx", ResxText.Create(("Pending.Hello", "First {Name}."), ("Pending.Bye", "Bye {Name}."))),
			("/src/B/Texts.resx", ResxText.Create(("Pending.Hello", "Second {Name}."), ("Button.Save", "Save"))),
			("/src/C/Labels.resx", ResxText.Create(("Button.Save", "Save"), ("Button.Cancel", "Cancel"))),
			("/src/C/Texts.de.resx", ResxText.Create(("Pending.Hello", "Erstens {Name}."), ("Button.Save", "Speichern"))),
			("/src/D/Labels.de.resx", ResxText.Create(("Button.Save", "Sichern"), ("Button.Save", "Sichern 2"))),
			("/src/E/Typo.zz.resx", ResxText.Create(("Pending.Bye", "Tschüss {Name}."))),
		];

	private static string Snapshot(GeneratorRun run)
		=> string.Join("\n=====\n", run.GeneratedSources.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key + "\n" + pair.Value));

	private static List<string> Diagnostics(GeneratorRun run)
		=> [.. run.GeneratorDiagnostics.Select(diagnostic => diagnostic.ToString()).OrderBy(text => text, StringComparer.Ordinal)];

	private static (string Path, string Text)[] Reorder((string Path, string Text)[] files, string order)
		=> [.. order.Select(digit => files[digit - '0'])];
}
