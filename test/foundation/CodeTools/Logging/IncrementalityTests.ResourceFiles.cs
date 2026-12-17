// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.CodeTools.Logging;

public sealed partial class IncrementalityTests
{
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
}
