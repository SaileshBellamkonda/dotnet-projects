// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of the small value types the pipeline is built from, and of how work is cancelled between two steps.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ModelTests
{
	#region EquatableArray

	/// <summary>
	/// Looping over an array visits every element in order, through the struct enumerator that <c>foreach</c> prefers.
	/// </summary>
	[Fact]
	public void EquatableArray_Foreach_VisitsEveryElementInOrder()
	{
		// Arrange
		EquatableArray<int> array = new([1, 2, 3]);
		List<int> seen = [];

		// Act
		foreach (int item in array)
		{
			seen.Add(item);
		}

		// Assert
		Assert.Equal([1, 2, 3], seen);
	}

	/// <summary>
	/// The enumerator is a struct, so looping allocates nothing, and the interface still works for LINQ.
	/// </summary>
	[Fact]
	public void EquatableArray_Enumerator_IsAStructAndTheInterfaceStillWorks()
	{
		// Arrange
		EquatableArray<string> array = new(["a", "b"]);

		// Act
		EquatableArray<string>.Enumerator enumerator = array.GetEnumerator();
		IEnumerable<string> asInterface = array;
		System.Collections.IEnumerable asLegacyInterface = array;

		// Assert
		Assert.True(typeof(EquatableArray<string>.Enumerator).IsValueType);
		Assert.True(enumerator.MoveNext());
		Assert.Equal("a", enumerator.Current);
		Assert.Equal(["a", "b"], asInterface.ToList());
		Assert.Equal(2, asLegacyInterface.Cast<object>().Count());
	}

	/// <summary>
	/// An array that was never filled, and the empty one, have no elements to visit.
	/// </summary>
	[Fact]
	public void EquatableArray_DefaultAndEmpty_HaveNoElements()
	{
		// Arrange
		EquatableArray<int> unset = default;

		// Act
		int visited = 0;

		foreach (int _ in unset)
		{
			visited++;
		}

		foreach (int _ in EquatableArray<int>.Empty)
		{
			visited++;
		}

		// Assert
		Assert.Equal(0, visited);
		Assert.Equal(0, unset.Length);
		Assert.Empty(unset.ToList());
	}

	#endregion

	#region MessageTemplate

	/// <summary>
	/// The derived values are the same when asked again, and describe the template.
	/// </summary>
	[Fact]
	public void MessageTemplate_DerivedValues_AreCachedAndCorrect()
	{
		// Arrange
		Assert.True(MessageTemplate.TryParse("Hello {Name}, you are {Age,3} years.", out MessageTemplate template, out _));

		// Act
		IReadOnlyList<TemplateHole> first = template.Holes;
		IReadOnlyList<TemplateHole> second = template.Holes;

		// Assert
		Assert.Same(first, second);
		Assert.Equal(["Name", "Age"], first.Select(hole => hole.Name));
		Assert.Equal(2, template.HoleCount);
		Assert.Equal("Hello ".Length + ", you are ".Length + " years.".Length, template.LiteralLength);
		Assert.Equal(template.LiteralLength, template.LiteralLength);
	}

	/// <summary>
	/// Two templates parsed from the same text are equal and hash the same, whether or not either has worked its derived values out.
	/// </summary>
	[Fact]
	public void MessageTemplate_Equality_IgnoresWhichDerivedValuesHaveBeenWorkedOut()
	{
		// Arrange
		Assert.True(MessageTemplate.TryParse("Hello {Name}.", out MessageTemplate used, out _));
		Assert.True(MessageTemplate.TryParse("Hello {Name}.", out MessageTemplate fresh, out _));
		Assert.True(MessageTemplate.TryParse("Hello {Other}.", out MessageTemplate other, out _));
		_ = used.Holes;
		_ = used.LiteralLength;

		// Act & Assert
		Assert.Equal(used, fresh);
		Assert.Equal(used.GetHashCode(), fresh.GetHashCode());
		Assert.NotEqual(used, other);
		Assert.False(used.Equals((MessageTemplate?)null));
	}

	#endregion

	#region TranslationEntry

	/// <summary>
	/// An entry carries its text as a template, parsed once when the file is read.
	/// </summary>
	[Fact]
	public void TranslationEntry_Create_ParsesAWellFormedText()
	{
		// Arrange & Act
		TranslationEntry entry = TranslationEntry.Create("Log.Hello", "Hallo {Name}.", null);

		// Assert
		Assert.NotNull(entry.Template);
		Assert.Null(entry.TemplateError);
		Assert.Equal(["Name"], entry.Template.Holes.Select(hole => hole.Name));
	}

	/// <summary>
	/// A text that is not a template keeps the reason, and has no template.
	/// </summary>
	[Fact]
	public void TranslationEntry_Create_KeepsTheReasonForAMalformedText()
	{
		// Arrange & Act
		TranslationEntry entry = TranslationEntry.Create("Log.Hello", "Hallo {Name", null);

		// Assert
		Assert.Null(entry.Template);
		Assert.Contains("never closed", entry.TemplateError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Reading a resource file parses every entry, so the planner never parses a text again.
	/// </summary>
	[Fact]
	public void ResxReader_Read_GivesEveryEntryItsTemplate()
	{
		// Arrange
		string xml = ResxText.Create(("Log.Good", "Gut {Name}."), ("Log.Bad", "Schlecht {Name"));

		// Act
		string? error = ResxReader.Read("/src/LogMessages.de.resx", xml, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		TranslationEntry good = Assert.Single(entries, entry => entry.Key == "Log.Good");
		TranslationEntry bad = Assert.Single(entries, entry => entry.Key == "Log.Bad");
		Assert.NotNull(good.Template);
		Assert.Null(bad.Template);
		Assert.NotNull(bad.TemplateError);
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Planning stops between two methods when it is cancelled.
	/// </summary>
	[Fact]
	public void Plan_WithACancelledToken_Throws()
	{
		// Arrange
		using CancellationTokenSource source = new();
		source.Cancel();

		// Act & Assert
		Assert.Throws<OperationCanceledException>(() => GenerationPlanner.Plan([Method("A")], [], [], source.Token));
	}

	/// <summary>
	/// Emitting stops between two methods when it is cancelled.
	/// </summary>
	[Fact]
	public void Emit_WithACancelledToken_Throws()
	{
		// Arrange
		using CancellationTokenSource source = new();
		GenerationPlan plan = GenerationPlanner.Plan([Method("A")], [], [], TestContext.Current.CancellationToken);
		LogClassModel model = Assert.Single(plan.Classes);
		source.Cancel();

		// Act & Assert
		Assert.Throws<OperationCanceledException>(() => LogClassEmitter.Emit(model, source.Token));
	}

	/// <summary>
	/// A driver run with a token that is already cancelled does not produce a result.
	/// </summary>
	[Fact]
	public void Driver_WithACancelledToken_Throws()
	{
		// Arrange
		using CancellationTokenSource source = new();
		source.Cancel();
		GeneratorDriver driver = GeneratorHarness.CreateDriver();
		Compilation compilation = GeneratorHarness.CreateCompilation(
		[
			LogSource.StaticClass("""
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
				public static partial void Hello(ILogger logger, string name);
				"""),
		]);

		// Act & Assert
		Assert.Throws<OperationCanceledException>(() => driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out _, source.Token));
	}

	private static LogMethodSpec Method(string name)
	{
		_ = MessageTemplate.TryParse("Hello.", out MessageTemplate template, out _);

		return new LogMethodSpec(
			new ContainerSpec("N", new EquatableArray<TypeNode>(new List<TypeNode> { new("class", "Log") }), "N.Log"),
			name,
			"public static partial",
			false,
			"logger",
			null,
			2,
			null,
			1,
			false,
			null,
			false,
			"Hello.",
			false,
			template,
			"Log." + name,
			null,
			null,
			EquatableArray<LogParameterSpec>.Empty,
			null,
			null,
			false);
	}

	#endregion
}
