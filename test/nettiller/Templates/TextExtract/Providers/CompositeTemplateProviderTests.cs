// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of <see cref="CompositeTemplateProvider"/>: the providers are asked in order; the first lookup that is not null wins even when it failed, and a template name is answered by the first provider that knows it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CompositeTemplateProviderTests
{
	private static readonly Dictionary<string, string> _widgets = new() { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE };

	private static LibraryTemplateProvider Working() => Provider(WIDGET_CATALOG, _widgets);

	private static LibraryTemplateProvider Broken() => Provider(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = BROKEN_TEMPLATE });

	private static LibraryTemplateProvider Without() => Provider(EMPTY_CATALOG, new Dictionary<string, string>());

	#region Constructor

	/// <summary>A null list is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Constructor_NullProviders_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => new CompositeTemplateProvider(null!));

		// Assert
		Assert.Equal("providers", exception.ParamName);
	}

	/// <summary>An empty list is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Constructor_EmptyProviders_ThrowsArgumentException()
	{
		// Arrange & Act
		ArgumentException exception = Assert.Throws<ArgumentException>(static () => new CompositeTemplateProvider([]));

		// Assert
		Assert.Equal("providers", exception.ParamName);
	}

	/// <summary>A list with a null entry is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Constructor_ProvidersWithANullEntry_ThrowsArgumentException()
	{
		// Arrange
		ITextExtractTemplateProvider[] providers = [Working(), null!];

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new CompositeTemplateProvider(providers));

		// Assert
		Assert.Equal("providers", exception.ParamName);
	}

	/// <summary>The list is copied: changing it afterwards neither removes nor adds a provider.</summary>
	[Fact]
	public void Constructor_ListChangedAfterwards_KeepsTheProvidersItWasGiven()
	{
		// Arrange
		RecordingTemplateProvider first = new("first", Working());
		RecordingTemplateProvider second = new("second", Working());
		List<ITextExtractTemplateProvider> list = [first];
		CompositeTemplateProvider composite = new(list);
		list.Clear();
		list.Add(second);

		// Act
		LibraryLookup? lookup = composite.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(1, first.FindCount);
		Assert.Equal(0, second.FindCount);
	}

	#endregion

	#region Find

	/// <summary>A null platform is rejected before any provider is asked, and the exception names the parameter.</summary>
	[Fact]
	public void Find_NullPlatform_ThrowsArgumentNullException()
	{
		// Arrange
		RecordingTemplateProvider recorder = new("recorder", Working());
		CompositeTemplateProvider composite = new([recorder]);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => composite.Find(null!, WIDGET_COMMAND));

		// Assert
		Assert.Equal("platform", exception.ParamName);
		Assert.Equal(0, recorder.FindCount);
	}

	/// <summary>A null command is rejected before any provider is asked, and the exception names the parameter.</summary>
	[Fact]
	public void Find_NullCommand_ThrowsArgumentNullException()
	{
		// Arrange
		RecordingTemplateProvider recorder = new("recorder", Working());
		CompositeTemplateProvider composite = new([recorder]);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => composite.Find(WIDGET_PLATFORM, null!));

		// Assert
		Assert.Equal("command", exception.ParamName);
		Assert.Equal(0, recorder.FindCount);
	}

	/// <summary>The first provider that has an entry decides: the later providers are not asked.</summary>
	[Fact]
	public void Find_FirstProviderHasAnEntry_ReturnsItAndDoesNotAskTheOthers()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider first = new("first", Identifying("one", WIDGET_PLATFORM, WIDGET_COMMAND), log);
		RecordingTemplateProvider second = new("second", Identifying("two", WIDGET_PLATFORM, WIDGET_COMMAND), log);
		CompositeTemplateProvider composite = new([first, second]);

		// Act
		LibraryLookup? lookup = composite.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(IdentifyingName("one", WIDGET_COMMAND), lookup.Set!.Name);
		Assert.Equal(["first"], log);
		Assert.Equal(0, second.FindCount);
	}

	/// <summary>A provider without an entry lets the next one be asked, in order, and the answer is the lookup of the provider that has the entry.</summary>
	[Fact]
	public void Find_FirstProviderHasNoEntry_FallsThroughToTheNext()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider first = new("first", Without(), log);
		RecordingTemplateProvider second = new("second", Identifying("two", WIDGET_PLATFORM, WIDGET_COMMAND), log);
		RecordingTemplateProvider third = new("third", Identifying("three", WIDGET_PLATFORM, WIDGET_COMMAND), log);
		CompositeTemplateProvider composite = new([first, second, third]);

		// Act
		LibraryLookup? lookup = composite.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(IdentifyingName("two", WIDGET_COMMAND), lookup.Set!.Name);
		Assert.Equal(["first", "second"], log);
	}

	/// <summary>A hand-written provider that has no entry falls through as well.</summary>
	[Fact]
	public void Find_HandWrittenProviderWithoutAnEntry_FallsThroughToTheNext()
	{
		// Arrange
		CompositeTemplateProvider composite = new([new EmptyTemplateProvider(), Working()]);

		// Act
		LibraryLookup? lookup = composite.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
	}

	/// <summary>A lookup that failed still wins: a broken override is visible and is not replaced by a later provider that has a working entry.</summary>
	[Fact]
	public void Find_FirstLookupFailed_ReturnsTheFailedLookupAndDoesNotAskTheNext()
	{
		// Arrange
		RecordingTemplateProvider broken = new("broken", Broken());
		RecordingTemplateProvider working = new("working", Working());
		CompositeTemplateProvider composite = new([broken, working]);

		// Act
		LibraryLookup? lookup = composite.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
		Assert.Null(lookup.Set);
		Assert.Contains(lookup.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX2015);
		Assert.Equal(0, working.FindCount);
	}

	/// <summary>When no provider has an entry the answer is null, and every provider was asked once, in order.</summary>
	[Fact]
	public void Find_NoProviderHasAnEntry_ReturnsNullAfterAskingAllInOrder()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider first = new("first", Without(), log);
		RecordingTemplateProvider second = new("second", Working(), log);
		RecordingTemplateProvider third = new("third", new EmptyTemplateProvider(), log);
		CompositeTemplateProvider composite = new([first, second, third]);

		// Act
		LibraryLookup? lookup = composite.Find("other_os", "show other");

		// Assert
		Assert.Null(lookup);
		Assert.Equal(["first", "second", "third"], log);
		Assert.Equal([("other_os", "show other")], third.Finds);
	}

	/// <summary>A composite of one provider answers like that provider.</summary>
	[Fact]
	public void Find_SingleProvider_AnswersLikeTheProvider()
	{
		// Arrange
		LibraryTemplateProvider inner = Working();
		CompositeTemplateProvider composite = new([inner]);

		// Act
		LibraryLookup? lookup = composite.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Same(inner.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Set, lookup.Set);
		Assert.Null(composite.Find("other_os", WIDGET_COMMAND));
	}

	/// <summary>A provider whose source is unusable throws, the composite lets the exception through, and no later provider replaces the broken source.</summary>
	[Fact]
	public void Find_ProviderThrows_ThrowsAndDoesNotAskTheNext()
	{
		// Arrange
		ThrowingTemplateProvider unusable = new(new IOException("The catalog cannot be read."));
		RecordingTemplateProvider working = new("working", Working());
		CompositeTemplateProvider composite = new([unusable, working]);

		// Act
		IOException exception = Assert.Throws<IOException>(() => composite.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Assert
		Assert.Equal("The catalog cannot be read.", exception.Message);
		Assert.Equal(1, unusable.Calls);
		Assert.Equal(0, working.FindCount);
	}

	/// <summary>The providers asked before the one that throws are not skipped: an earlier provider with an entry prevents the exception altogether.</summary>
	[Fact]
	public void Find_EarlierProviderHasAnEntry_NeverReachesTheProviderThatThrows()
	{
		// Arrange
		ThrowingTemplateProvider unusable = new(new IOException("The catalog cannot be read."));
		CompositeTemplateProvider composite = new([Working(), unusable]);

		// Act
		LibraryLookup? lookup = composite.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(0, unusable.Calls);
	}

	#endregion

	#region GetTemplate

	/// <summary>A null name is rejected before any provider is asked, and the exception names the parameter.</summary>
	[Fact]
	public void GetTemplate_NullName_ThrowsArgumentNullException()
	{
		// Arrange
		RecordingTemplateProvider recorder = new("recorder", Working());
		CompositeTemplateProvider composite = new([recorder]);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => composite.GetTemplate(null!));

		// Assert
		Assert.Equal("name", exception.ParamName);
		Assert.Equal(0, recorder.GetTemplateCount);
	}

	/// <summary>The first provider that knows the name decides: its result is returned and the later providers are not asked.</summary>
	[Fact]
	public void GetTemplate_FirstProviderKnowsTheName_ReturnsItsResultAndDoesNotAskTheOthers()
	{
		// Arrange
		RecordingTemplateProvider first = new("first", Working());
		RecordingTemplateProvider second = new("second", Working());
		CompositeTemplateProvider composite = new([first, second]);

		// Act
		TemplateParseResult result = composite.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Same(Assert.Single(first.Results), result);
		Assert.Equal(0, second.GetTemplateCount);
	}

	/// <summary>A provider that does not know the name (the result with the single diagnostic TX2014) lets the next one be asked, and the answer is the result of the provider that knows it.</summary>
	[Fact]
	public void GetTemplate_FirstProviderDoesNotKnowTheName_FallsThroughToTheNext()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider first = new("first", Without(), log);
		RecordingTemplateProvider second = new("second", Working(), log);
		CompositeTemplateProvider composite = new([first, second]);

		// Act
		TemplateParseResult result = composite.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Same(Assert.Single(second.Results), result);
		Assert.Equal(["first", "second"], log);
	}

	/// <summary>A provider whose template has errors knows the name: its failed result is returned and a later provider with a working template of the same name is not asked.</summary>
	[Fact]
	public void GetTemplate_FirstTemplateHasErrors_ReturnsTheFailedResultAndDoesNotAskTheNext()
	{
		// Arrange
		RecordingTemplateProvider broken = new("broken", Broken());
		RecordingTemplateProvider working = new("working", Working());
		CompositeTemplateProvider composite = new([broken, working]);

		// Act
		TemplateParseResult result = composite.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Same(Assert.Single(broken.Results), result);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX2014);
		Assert.Equal(0, working.GetTemplateCount);
	}

	/// <summary>A template with errors whose only diagnostic is not TX2014 is known as well: the rule is the code, not the count.</summary>
	[Fact]
	public void GetTemplate_FirstTemplateFailedWithASingleOtherDiagnostic_IsStillKnown()
	{
		// Arrange
		LibraryTemplateProvider source = Provider(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = "textextract 1\nfield NAME `\\S+` bogus\nstate Start\n\tmatch `{{NAME}}` then emit\n" });
		TemplateParseResult probe = source.GetTemplate(WIDGET_TEMPLATE_NAME);
		Assert.False(probe.Succeeded);
		Assert.Equal(DiagnosticCodes.TX0105, Assert.Single(probe.Diagnostics).Code);
		RecordingTemplateProvider unsupported = new("unsupported", source);
		RecordingTemplateProvider working = new("working", Working());
		CompositeTemplateProvider composite = new([unsupported, working]);

		// Act
		TemplateParseResult result = composite.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Same(Assert.Single(unsupported.Results), result);
		Assert.Equal(0, working.GetTemplateCount);
	}

	/// <summary>When no provider knows the name, every provider is asked in order and the result of the last one is returned.</summary>
	[Fact]
	public void GetTemplate_NoProviderKnowsTheName_ReturnsTheResultOfTheLastProvider()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		RecordingTemplateProvider first = new("first", Without(), log);
		RecordingTemplateProvider second = new("second", Working(), log);
		RecordingTemplateProvider third = new("third", new EmptyTemplateProvider(), log);
		CompositeTemplateProvider composite = new([first, second, third]);

		// Act
		TemplateParseResult result = composite.GetTemplate("absent");

		// Assert
		Assert.False(result.Succeeded);
		Assert.Equal(DiagnosticCodes.TX2014, Assert.Single(result.Diagnostics).Code);
		Assert.Same(Assert.Single(third.Results), result);
		Assert.Equal(["first", "second", "third"], log);
		Assert.Equal(["absent"], third.Names);
	}

	/// <summary>A composite of one provider answers like that provider.</summary>
	[Fact]
	public void GetTemplate_SingleProvider_AnswersLikeTheProvider()
	{
		// Arrange
		RecordingTemplateProvider inner = new("inner", Working());
		CompositeTemplateProvider composite = new([inner]);

		// Act
		TemplateParseResult known = composite.GetTemplate(WIDGET_TEMPLATE_NAME);
		TemplateParseResult unknown = composite.GetTemplate("absent");

		// Assert
		Assert.True(known.Succeeded);
		Assert.False(unknown.Succeeded);
		Assert.Equal(2, inner.GetTemplateCount);
	}

	/// <summary>A provider whose source is unusable throws, the composite lets the exception through, and no later provider is asked.</summary>
	[Fact]
	public void GetTemplate_ProviderThrows_ThrowsAndDoesNotAskTheNext()
	{
		// Arrange
		ThrowingTemplateProvider unusable = new(new InvalidOperationException("The catalog has errors."));
		RecordingTemplateProvider working = new("working", Working());
		CompositeTemplateProvider composite = new([unusable, working]);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => composite.GetTemplate(WIDGET_TEMPLATE_NAME));

		// Assert
		Assert.Equal("The catalog has errors.", exception.Message);
		Assert.Equal(0, working.GetTemplateCount);
	}

	#endregion
}
