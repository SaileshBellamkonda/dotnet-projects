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
public sealed class IncrementalityTests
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

	#region Translation files

	/// <summary>
	/// Adding a translation for one class regenerates that class and leaves the other cached.
	/// </summary>
	[Fact]
	public void Advance_AfterAddingATranslationOfOneClass_RegeneratesOnlyThatClass()
	{
		// Arrange
		GeneratorRun first = Start();
		InMemoryAdditionalText german = new(RESX_PATH, ResxText.Create(("A.Greet", "Hallo {Name}.")));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver.AddAdditionalTexts([german]), first.InputCompilation);

		// Assert
		Dictionary<string, IncrementalStepRunReason> classes = ClassReasons(second);
		Assert.Equal(IncrementalStepRunReason.Modified, classes[A_KEY]);
		Assert.True(IsReused(classes[B_KEY]), "B: " + classes[B_KEY]);
		AssertReused(second, PARSE_METHODS);
		Assert.Contains(Outputs(second, READ_TRANSLATIONS), output => output.Reason == IncrementalStepRunReason.New);
		Assert.Contains("Hallo ", second.GeneratedSources["N.A.LocalizedLog.g.cs"], StringComparison.Ordinal);
		Assert.Equal(first.GeneratedSources["N.B.LocalizedLog.g.cs"], second.GeneratedSources["N.B.LocalizedLog.g.cs"]);
	}

	/// <summary>
	/// Removing the translation again takes the class back to what it was.
	/// </summary>
	[Fact]
	public void Advance_AfterRemovingTheTranslation_RegeneratesTheClassBackToTheOriginal()
	{
		// Arrange
		InMemoryAdditionalText german = new(RESX_PATH, ResxText.Create(("A.Greet", "Hallo {Name}.")));
		GeneratorRun initial = Start();
		GeneratorRun withTranslation = GeneratorHarness.Advance(initial.Driver.AddAdditionalTexts([german]), initial.InputCompilation);

		// Act
		GeneratorRun without = GeneratorHarness.Advance(withTranslation.Driver.RemoveAdditionalTexts([german]), initial.InputCompilation);

		// Assert
		Dictionary<string, IncrementalStepRunReason> classes = ClassReasons(without);
		Assert.Equal(IncrementalStepRunReason.Modified, classes[A_KEY]);
		Assert.True(IsReused(classes[B_KEY]), "B: " + classes[B_KEY]);
		Assert.Equal(initial.GeneratedSources["N.A.LocalizedLog.g.cs"], without.GeneratedSources["N.A.LocalizedLog.g.cs"]);
		Assert.DoesNotContain("Hallo", without.AllGeneratedSource, StringComparison.Ordinal);
	}

	/// <summary>
	/// Editing the text of a translation regenerates the class it belongs to and no other.
	/// </summary>
	[Fact]
	public void Advance_AfterEditingATranslation_RegeneratesOnlyThatClass()
	{
		// Arrange
		InMemoryAdditionalText german = new(RESX_PATH, ResxText.Create(("A.Greet", "Hallo {Name}."), ("B.Farewell", "Tschüss {Name}.")));
		GeneratorRun initial = Start(german);
		InMemoryAdditionalText edited = new(RESX_PATH, ResxText.Create(("A.Greet", "Guten Tag {Name}."), ("B.Farewell", "Tschüss {Name}.")));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(initial.Driver.ReplaceAdditionalText(german, edited), initial.InputCompilation);

		// Assert
		Dictionary<string, IncrementalStepRunReason> classes = ClassReasons(second);
		Assert.Equal(IncrementalStepRunReason.Modified, classes[A_KEY]);
		Assert.True(IsReused(classes[B_KEY]), "B: " + classes[B_KEY]);
		Assert.Contains("Guten Tag ", second.GeneratedSources["N.A.LocalizedLog.g.cs"], StringComparison.Ordinal);
	}

	/// <summary>
	/// A resource file whose entries are not the keys of any method is read, but changes nothing the plan holds: no class is
	/// regenerated and the plan is unchanged.
	/// </summary>
	[Fact]
	public void Advance_AfterAddingATranslationFileOfNoMethod_LeavesThePlanAndTheClassesAlone()
	{
		// Arrange
		GeneratorRun first = Start();
		InMemoryAdditionalText german = new(RESX_PATH, ResxText.Create(("Nothing.Matches", "Nichts.")));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver.AddAdditionalTexts([german]), first.InputCompilation);

		// Assert
		Assert.Contains(Outputs(second, READ_TRANSLATIONS), output => output.Reason == IncrementalStepRunReason.New);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Empty(second.GeneratorDiagnosticIds);
		Assert.Equal(first.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// Editing an entry that is not the key of a method, in a file that also holds some, regenerates nothing.
	/// </summary>
	[Fact]
	public void Advance_AfterEditingAnUnrelatedEntryOfATranslationFile_LeavesThePlanAndTheClassesAlone()
	{
		// Arrange
		InMemoryAdditionalText german = new(RESX_PATH, ResxText.Create(("A.Greet", "Hallo {Name}."), ("Button.Save", "Speichern")));
		GeneratorRun initial = Start(german);
		InMemoryAdditionalText edited = new(RESX_PATH, ResxText.Create(("A.Greet", "Hallo {Name}."), ("Button.Save", "Sichern")));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(initial.Driver.ReplaceAdditionalText(german, edited), initial.InputCompilation);

		// Assert
		Assert.Contains(Outputs(second, READ_TRANSLATIONS), output => output.Reason == IncrementalStepRunReason.Modified);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(initial.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// A file that is not a resx file is ignored: no step reads it.
	/// </summary>
	[Theory]
	[InlineData("/src/readme.txt")]
	[InlineData("/src/LogMessages.de.txt")]
	[InlineData("/src/Messages.resx.bak")]
	[InlineData("/src/notes.xml")]
	public void Advance_AfterAddingAFileThatIsNotAResx_IgnoresIt(string path)
	{
		// Arrange
		GeneratorRun first = StartWithPending(new InMemoryAdditionalText(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}."))));
		InMemoryAdditionalText unrelated = new(path, ResxText.Create(("A.Greet", "Hallo {Name}."), ("C.Look", "Schau {Name}.")));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver.AddAdditionalTexts([unrelated]), first.InputCompilation);

		// Assert
		Assert.DoesNotContain(Outputs(second, READ_TRANSLATIONS), output => output.Reason is IncrementalStepRunReason.New or IncrementalStepRunReason.Modified);
		AssertReused(second, READ_NEUTRAL);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(first.AllGeneratedSource, second.AllGeneratedSource);
		Assert.Equal(first.GeneratorDiagnosticIds, second.GeneratorDiagnosticIds);
	}

	#endregion

	#region Resource files without a culture

	/// <summary>
	/// While no method lacks a message in its attribute, a resource file without a culture is never opened.
	/// </summary>
	[Fact]
	public void Start_WithoutAPendingMethod_NeverReadsANeutralFile()
	{
		// Arrange
		CountingAdditionalText neutral = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}."), ("Button.Save", "Save")));

		// Act
		GeneratorRun run = Start(neutral);

		// Assert
		Assert.Equal(0, neutral.Reads);
		ImmutableArray<TranslationFileSpec> read = Assert.IsType<ImmutableArray<TranslationFileSpec>>(Assert.Single(Outputs(run, READ_NEUTRAL)).Value);
		Assert.True(read.IsEmpty);
	}

	/// <summary>
	/// A translation file is read whether or not a method is pending, a neutral file only when one is.
	/// </summary>
	[Fact]
	public void Start_WithAPendingMethod_ReadsTheNeutralFileButNotTwice()
	{
		// Arrange
		CountingAdditionalText neutral = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}.")));
		CountingAdditionalText german = new(RESX_PATH, ResxText.Create(("C.Look", "Schau {Name}.")));

		// Act
		GeneratorRun run = StartWithPending(neutral, german);

		// Assert
		Assert.Equal(1, neutral.Reads);
		Assert.Equal(1, german.Reads);
		ImmutableArray<TranslationFileSpec> read = Assert.IsType<ImmutableArray<TranslationFileSpec>>(Assert.Single(Outputs(run, READ_NEUTRAL)).Value);
		Assert.Equal(NEUTRAL_PATH, Assert.Single(read).Path);
		Assert.Contains("See ", run.GeneratedSources["N.C.LocalizedLog.g.cs"], StringComparison.Ordinal);
	}

	/// <summary>
	/// Running again over the same input does not read the neutral file again.
	/// </summary>
	[Fact]
	public void Advance_OverTheSameInputWithAPendingMethod_DoesNotReadTheNeutralFileAgain()
	{
		// Arrange
		CountingAdditionalText neutral = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}.")));
		GeneratorRun first = StartWithPending(neutral);

		// Act
		GeneratorRun second = GeneratorHarness.Advance(first.Driver, first.InputCompilation);

		// Assert
		Assert.Equal(1, neutral.Reads);
		AssertReused(second, READ_NEUTRAL);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
	}

	/// <summary>
	/// Editing a file without a culture while no method is pending leaves the plan cached and the new content unread.
	/// </summary>
	[Fact]
	public void Advance_AfterEditingANeutralFileWhileNothingIsPending_LeavesThePlanCachedAndReadsNothing()
	{
		// Arrange
		InMemoryAdditionalText before = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}.")));
		GeneratorRun initial = Start(before);
		CountingAdditionalText after = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "Look at {Name}.")));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(initial.Driver.ReplaceAdditionalText(before, after), initial.InputCompilation);

		// Assert
		Assert.Equal(0, after.Reads);
		AssertReused(second, READ_NEUTRAL);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(initial.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// Editing the text of a pending method in its file without a culture plans again and regenerates that method's class only.
	/// </summary>
	[Fact]
	public void Advance_AfterEditingANeutralFileWhilePending_ReplansAndRegeneratesOnlyThatClass()
	{
		// Arrange
		InMemoryAdditionalText before = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}.")));
		GeneratorRun initial = StartWithPending(before);
		CountingAdditionalText after = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "Look at {Name}.")));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(initial.Driver.ReplaceAdditionalText(before, after), initial.InputCompilation);

		// Assert
		Assert.Equal(1, after.Reads);
		Assert.Contains(Outputs(second, READ_NEUTRAL), output => output.Reason == IncrementalStepRunReason.Modified);
		Assert.Contains(Outputs(second, PLAN), output => output.Reason == IncrementalStepRunReason.Modified);
		Dictionary<string, IncrementalStepRunReason> classes = ClassReasons(second);
		Assert.Equal(IncrementalStepRunReason.Modified, classes[C_KEY]);
		Assert.True(IsReused(classes[A_KEY]), "A: " + classes[A_KEY]);
		Assert.True(IsReused(classes[B_KEY]), "B: " + classes[B_KEY]);
		Assert.Contains("Look at ", second.GeneratedSources["N.C.LocalizedLog.g.cs"], StringComparison.Ordinal);
		Assert.DoesNotContain("See ", second.GeneratedSources["N.C.LocalizedLog.g.cs"], StringComparison.Ordinal);
	}

	/// <summary>
	/// Editing an entry that is not the text of any method, in a file that is read, plans again to the same plan.
	/// </summary>
	[Fact]
	public void Advance_AfterEditingAnUnrelatedEntryOfANeutralFileWhilePending_RegeneratesNothing()
	{
		// Arrange
		InMemoryAdditionalText before = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}."), ("Button.Save", "Save")));
		GeneratorRun initial = StartWithPending(before);
		InMemoryAdditionalText after = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}."), ("Button.Save", "Keep")));

		// Act
		GeneratorRun second = GeneratorHarness.Advance(initial.Driver.ReplaceAdditionalText(before, after), initial.InputCompilation);

		// Assert
		Assert.Contains(Outputs(second, READ_NEUTRAL), output => output.Reason == IncrementalStepRunReason.Modified);
		AssertReused(second, PLAN);
		AssertReused(second, CLASSES);
		Assert.Equal(initial.AllGeneratedSource, second.AllGeneratedSource);
	}

	/// <summary>
	/// Adding the file that holds a pending method's text turns an error into a generated class, and removing it turns it back.
	/// </summary>
	[Fact]
	public void Advance_AddingAndRemovingTheNeutralFile_TogglesThePendingMethod()
	{
		// Arrange
		GeneratorRun withoutFile = StartWithPending();
		InMemoryAdditionalText neutral = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}.")));

		// Act
		GeneratorRun withFile = GeneratorHarness.Advance(withoutFile.Driver.AddAdditionalTexts([neutral]), withoutFile.InputCompilation);
		GeneratorRun removed = GeneratorHarness.Advance(withFile.Driver.RemoveAdditionalTexts([neutral]), withoutFile.InputCompilation);

		// Assert
		Assert.Equal(["GBLOG028"], withoutFile.GeneratorDiagnosticIds);
		Assert.False(withoutFile.GeneratedSources.ContainsKey("N.C.LocalizedLog.g.cs"));
		Assert.Empty(withFile.GeneratorDiagnosticIds);
		Assert.Equal(IncrementalStepRunReason.New, ClassReasons(withFile)[C_KEY]);
		Assert.True(IsReused(ClassReasons(withFile)[A_KEY]));
		Assert.Equal(["GBLOG028"], removed.GeneratorDiagnosticIds);
		Assert.False(removed.GeneratedSources.ContainsKey("N.C.LocalizedLog.g.cs"));
	}

	/// <summary>
	/// Once the last pending method gets a message in its attribute, the neutral files are no longer read.
	/// </summary>
	[Fact]
	public void Advance_AfterThePendingMethodGetsAMessage_StopsReadingNeutralFiles()
	{
		// Arrange
		CountingAdditionalText neutral = new(NEUTRAL_PATH, ResxText.Create(("C.Look", "See {Name}.")));
		GeneratorRun initial = StartWithPending(neutral);
		Compilation edited = Edit(initial.InputCompilation, C_PATH, "[LocalizedLoggerMessage(LogLevel.Information)]", "[LocalizedLoggerMessage(LogLevel.Information, \"Own {Name}.\")]");

		// Act
		GeneratorRun second = GeneratorHarness.Advance(initial.Driver, edited);

		// Assert
		Assert.Equal(1, neutral.Reads);
		ImmutableArray<TranslationFileSpec> read = Assert.IsType<ImmutableArray<TranslationFileSpec>>(Assert.Single(Outputs(second, READ_NEUTRAL)).Value);
		Assert.True(read.IsEmpty);
		Assert.Contains("Own ", second.GeneratedSources["N.C.LocalizedLog.g.cs"], StringComparison.Ordinal);
		Assert.DoesNotContain("See ", second.GeneratedSources["N.C.LocalizedLog.g.cs"], StringComparison.Ordinal);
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
