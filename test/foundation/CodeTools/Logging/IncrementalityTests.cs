// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests that the incremental pipeline reuses its work: after an edit only the steps the edit touches run again, and an edit
/// that changes nothing the generator reads leaves every output cached.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class IncrementalityTests
{
	private const string A_PATH = "/src/A.cs";
	private const string B_PATH = "/src/B.cs";
	private const string OTHER_PATH = "/src/Other.cs";
	private const string C_PATH = "/src/C.cs";
	private const string RESX_PATH = "/src/Resources/LogMessages.de.resx";
	private const string NEUTRAL_PATH = "/src/Resources/Texts.resx";
	private const string A_KEY = "N.A";
	private const string B_KEY = "N.B";
	private const string C_KEY = "N.C";
	private const string PARSE_METHODS = LocalizedLoggerMessageGenerator.StepNames.PARSE_METHODS;
	private const string READ_TRANSLATIONS = LocalizedLoggerMessageGenerator.StepNames.READ_TRANSLATIONS;
	private const string READ_NEUTRAL = LocalizedLoggerMessageGenerator.StepNames.READ_NEUTRAL;
	private const string PLAN = LocalizedLoggerMessageGenerator.StepNames.PLAN;
	private const string CLASSES = LocalizedLoggerMessageGenerator.StepNames.CLASSES;

	private const string A_SOURCE = """
		namespace N
		{
			public static partial class A
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public static partial void Greet(ILogger logger, string name);
			}

			public class Helper
			{
				public int Add(int a, int b)
				{
					return a + b;
				}
			}
		}
		""";

	private const string B_SOURCE = """
		namespace N
		{
			public static partial class B
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Bye {Name}.")]
				public static partial void Farewell(ILogger logger, string name);
			}
		}
		""";

	private const string C_SOURCE = """
		namespace N
		{
			public static partial class C
			{
				[LocalizedLoggerMessage(LogLevel.Information)]
				public static partial void Look(ILogger logger, string name);
			}
		}
		""";

	private const string OTHER_SOURCE = """
		public class Other
		{
			public int Compute(int x)
			{
				return x + 1;
			}
		}
		""";

	#region Nothing changed

	/// <summary>
	/// Running again over the very same compilation reuses everything.
	/// </summary>
	[Fact]
	public void Advance_OverTheSameCompilation_IsFullyCached()
	{
		// Arrange
		GeneratorRun first = Start();

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, first.InputCompilation);

		// Assert
		AssertReused(second, PARSE_METHODS);
		AssertReused(second, READ_TRANSLATIONS);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(first.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// Adding a file with no logging method reuses every step.
	/// </summary>
	[Fact]
	public void Advance_AfterAddingAnUnrelatedSyntaxTree_ReusesEverything()
	{
		// Arrange
		GeneratorRun first = Start();
		Compilation edited = first.InputCompilation.AddSyntaxTrees(GeneratorHarness.ParseTree("/src/Added.cs", "public class Added { public int Value => 1; }"));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, edited);

		// Assert
		Assert.NotEmpty(Outputs(second, PARSE_METHODS));
		AssertReused(second, PARSE_METHODS);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(first.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// Editing the body of a method in a file that has no logging method reuses every step.
	/// </summary>
	[Fact]
	public void Advance_AfterEditingAMethodBodyInAnotherFile_ReusesEverything()
	{
		// Arrange
		GeneratorRun first = Start();
		Compilation edited = Edit(first.InputCompilation, OTHER_PATH, "return x + 1;", "return x + 2;");

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, edited);

		// Assert
		AssertReused(second, PARSE_METHODS);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(first.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// Editing the body of a method below the logging method in the same file leaves the logging method's model unchanged.
	/// </summary>
	[Fact]
	public void Advance_AfterEditingAMethodBodyBelowTheLoggingMethod_ReusesEveryOutput()
	{
		// Arrange
		GeneratorRun first = Start();
		Compilation edited = Edit(first.InputCompilation, A_PATH, "return a + b;", "return a + b + 1;");

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, edited);

		// Assert
		AssertReused(second, PARSE_METHODS);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(first.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// Editing a comment inside the logging type, below the method, leaves its model unchanged.
	/// </summary>
	[Fact]
	public void Advance_AfterAddingACommentBelowTheLoggingMethod_ReusesEveryOutput()
	{
		// Arrange
		GeneratorRun first = Start();
		Compilation edited = Edit(first.InputCompilation, A_PATH, "public class Helper", "// a comment about the helper\n\tpublic class Helper");

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, edited);

		// Assert
		AssertReused(second, PARSE_METHODS);
		AssertReused(second, CLASSES);
	}

	/// <summary>
	/// Adding text above the logging method moves it without changing it: the method is read again, because where it is belongs to what
	/// the read reports, but the plan and the classes are reused, so nothing is emitted again.
	/// </summary>
	[Fact]
	public void Advance_AfterAddingTextAboveTheLoggingMethod_ReusesThePlanAndTheClasses()
	{
		// Arrange
		GeneratorRun first = Start();
		Compilation edited = Edit(first.InputCompilation, A_PATH, "public static partial class A", "public static partial class A /* a comment that moves the method */");

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, edited);

		// Assert
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(first.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// Inserting lines above a method that has a warning keeps the classes cached and moves the warning: it is reported again where
	/// the argument is now, not where it was.
	/// </summary>
	[Fact]
	public void Advance_AfterInsertingLinesAboveAWarning_ReportsItAtTheNewLine()
	{
		// Arrange
		const string source = """
			public static partial class Noisy
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello.")]
				public static partial void Greet(ILogger logger, string name);
			}
			""";
		GeneratorDriver driver = GeneratorHarness.CreateDriver();
		GeneratorRun first = GeneratorHarness.Advance(driver, GeneratorHarness.CreateCompilation([(A_PATH, LogSource.Wrap(source))]));
		Compilation edited = Edit(first.InputCompilation, A_PATH, "public static partial class Noisy", "// one\n// two\n// three\npublic static partial class Noisy");

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, edited);

		// Assert
		Diagnostic before = Assert.Single(first.GeneratorDiagnostics);
		Diagnostic after = Assert.Single(second.GeneratorDiagnostics);
		Assert.Equal("GBLOG014", after.Id);
		Assert.Equal(before.Location.GetLineSpan().StartLinePosition.Line + 3, after.Location.GetLineSpan().StartLinePosition.Line);
		AssertReused(second, CLASSES);
	}

	#endregion

	#region Something that matters changed

	/// <summary>
	/// Editing anything the generator reads about a method makes that method's class regenerate, and leaves other classes alone.
	/// </summary>
	[Theory]
	[InlineData("\"Hello {Name}.\"", "\"Hi {Name}.\"")]
	[InlineData("LogLevel.Information", "LogLevel.Warning")]
	[InlineData("string name", "object name")]
	[InlineData("void Greet(", "void Salute(")]
	[InlineData("\"Hello {Name}.\")]", "\"Hello {Name}.\", EventName = \"Greeting\")]")]
	[InlineData("\"Hello {Name}.\")]", "\"Hello {Name}.\", ResourceKey = \"Custom.Greet\")]")]
	[InlineData("\"Hello {Name}.\")]", "\"Hello {Name}.\", SkipEnabledCheck = true)]")]
	[InlineData("public static partial void Greet", "internal static partial void Greet")]
	[InlineData("ILogger logger, string name", "ILogger logger, string name, int extra")]
	public void Advance_AfterEditingTheLoggingMethod_RegeneratesOnlyItsClass(string find, string replacement)
	{
		// Arrange
		GeneratorRun first = Start();
		Compilation edited = Edit(first.InputCompilation, A_PATH, find, replacement);

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, edited);

		// Assert
		Assert.Contains(Outputs(second, PARSE_METHODS), output => output.Reason == IncrementalStepRunReason.Modified);
		Dictionary<string, IncrementalStepRunReason> classes = ClassReasons(second);
		Assert.Equal(IncrementalStepRunReason.Modified, classes[A_KEY]);
		Assert.True(IsReused(classes[B_KEY]), "B: " + classes[B_KEY]);
		Assert.Equal(first.GeneratedSources["N.B.LocalizedLog.g.cs"], second.GeneratedSources["N.B.LocalizedLog.g.cs"]);
	}

	/// <summary>
	/// A new file with a logging method adds one class and leaves the existing classes cached.
	/// </summary>
	[Fact]
	public void Advance_AfterAddingAnotherLoggingClass_AddsOneOutput()
	{
		// Arrange
		GeneratorRun first = Start();
		string added = LogSource.Wrap("""
			namespace N
			{
				public static partial class C
				{
					[LocalizedLoggerMessage(LogLevel.Information, "See {Name}.")]
					public static partial void Look(ILogger logger, string name);
				}
			}
			""");
		Compilation edited = first.InputCompilation.AddSyntaxTrees(GeneratorHarness.ParseTree("/src/C.cs", added));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, edited);

		// Assert
		Dictionary<string, IncrementalStepRunReason> classes = ClassReasons(second);
		Assert.True(IsReused(classes[A_KEY]), "A: " + classes[A_KEY]);
		Assert.True(IsReused(classes[B_KEY]), "B: " + classes[B_KEY]);
		Assert.Equal(IncrementalStepRunReason.New, classes["N.C"]);
		Assert.Equal(3, second.GeneratedSources.Count);
	}

	#endregion

	private static GeneratorRun Start(params AdditionalText[] texts) => Start(texts, withPending: false);

	private static GeneratorRun StartWithPending(params AdditionalText[] texts) => Start(texts, withPending: true);

	private static GeneratorRun Start(IReadOnlyList<AdditionalText> texts, bool withPending)
	{
		GeneratorDriver driver = GeneratorHarness.CreateDriver(texts);
		List<(string Path, string Text)> sources =
		[
			(A_PATH, LogSource.Wrap(A_SOURCE)),
			(B_PATH, LogSource.Wrap(B_SOURCE)),
			(OTHER_PATH, OTHER_SOURCE),
		];

		if (withPending)
		{
			sources.Add((C_PATH, LogSource.Wrap(C_SOURCE)));
		}

		return GeneratorHarness.Advance(driver, GeneratorHarness.CreateCompilation(sources));
	}

	private static Compilation Edit(Compilation compilation, string path, string find, string replacement)
	{
		SyntaxTree old = compilation.SyntaxTrees.Single(tree => tree.FilePath == path);
		string text = old.ToString();
		Assert.Contains(find, text, StringComparison.Ordinal);

		return compilation.ReplaceSyntaxTree(old, GeneratorHarness.ParseTree(path, text.Replace(find, replacement, StringComparison.Ordinal)));
	}

	private static List<(object Value, IncrementalStepRunReason Reason)> Outputs(GeneratorRun run, string step)
	{
		GeneratorRunResult result = run.Driver.GetRunResult().Results[0];

		return result.TrackedSteps.TryGetValue(step, out ImmutableArray<IncrementalGeneratorRunStep> steps)
			? [.. steps.SelectMany(candidate => candidate.Outputs)]
			: [];
	}

	private static Dictionary<string, IncrementalStepRunReason> ClassReasons(GeneratorRun run)
		=> Outputs(run, CLASSES).ToDictionary(output => ((LogClassModel)output.Value).Container.MetadataKey, output => output.Reason, StringComparer.Ordinal);

	private static bool IsReused(IncrementalStepRunReason reason)
		=> reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged;

	private static void AssertReused(GeneratorRun run, string step)
		=> Assert.All(Outputs(run, step), output => Assert.True(IsReused(output.Reason), step + ": " + output.Reason));
}
