// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// End-to-end tests of the <c>LocalizedLoggerMessage</c> generator: <see cref="BehaviorLog"/> and its translations are compiled
/// together with this class by the real compiler, so these tests run the generated code.
/// </summary>
/// <remarks>
/// <para>
/// Expected texts are built with the same culture the code under test must have used, so the assertions do not depend on the
/// version of the ICU data the machine has.
/// </para>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Template selection by culture and its fall-back chain</item>
///   <item>Value formatting culture and where the culture comes from</item>
///   <item>Structured properties and the <c>{OriginalFormat}</c> template</item>
///   <item>Null values, collections, levels, event ids and exceptions</item>
/// </list>
/// </para>
/// </remarks>
[Collection(LogCultureCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LocalizedLoggingBehaviorTests
{
	private static readonly DateTime _date = new(2026, 10, 29, 8, 30, 0, DateTimeKind.Unspecified);

	private static string Text(string culture, FormattableString text) => text.ToString(CultureInfo.GetCultureInfo(culture));

	#region Template selection

	/// <summary>
	/// A culture without a translation gets the neutral message from the attribute.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithoutATranslation_UsesTheNeutralMessage()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "ja-JP");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("en-US", $"Order 7 costs {1234.5m:N2} on {_date:d}."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// The UI culture selects the template: a German UI culture renders the German translation.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithAGermanUiCulture_UsesTheGermanTranslation()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("de-DE", $"Bestellung 7 kostet {1234.5m:N2} am {_date:d}."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A regional culture with no file of its own falls back to the language: de-CH renders the <c>de</c> translation.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithARegionalCultureWithoutAFile_FallsBackToTheLanguage()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-CH", uiCulture: "de-CH");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("de-CH", $"Bestellung 7 kostet {1234.5m:N2} am {_date:d}."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A culture with its own file wins over its language: de-AT renders the Austrian translation.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithARegionalCultureThatHasAFile_UsesThatFile()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-AT", uiCulture: "de-AT");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("de-AT", $"Bestellung 7 kostet {1234.5m:N2} am {_date:d} (Österreich)."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// Another language gets its own translation.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithAFrenchUiCulture_UsesTheFrenchTranslation()
	{
		// Arrange
		using CultureScope scope = new(culture: "fr-FR", uiCulture: "fr-FR");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("fr-FR", $"Commande 7 coûte {1234.5m:N2} le {_date:d}."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A method that has no entry in a culture's file renders its neutral message in that culture.
	/// </summary>
	[Fact]
	public void DiskFull_WithoutAFrenchEntry_UsesTheNeutralMessage()
	{
		// Arrange
		using CultureScope scope = new(culture: "fr-FR", uiCulture: "fr-FR");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.DiskFull(logger, "C:", 0.875, 3);

		// Assert
		Assert.Equal(Text("fr-FR", $"Disk C: is {0.875:P0} full after 3 writes."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A translation may put the placeholders in another order than the neutral message.
	/// </summary>
	[Fact]
	public void DiskFull_WithAGermanTranslation_ReordersThePlaceholders()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.DiskFull(logger, "C:", 0.875, 3);

		// Assert
		Assert.Equal(Text("de-DE", $"3 Schreibvorgänge: Datenträger C: ist zu {0.875:P0} voll."), logger.OnlyEntry.Message);
	}

	#endregion

	#region Culture sources

	/// <summary>
	/// The template comes from the UI culture and the values from the current culture, so the two can differ.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithDifferentCultureAndUiCulture_SelectsTheTemplateByUiCultureAndFormatsByCulture()
	{
		// Arrange
		using CultureScope scope = new(culture: "fr-FR", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("fr-FR", $"Bestellung 7 kostet {1234.5m:N2} am {_date:d}."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// <see cref="LogCulture.Current"/> overrides both ambient cultures.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithALogCulture_IgnoresTheAmbientCultures()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US", logCulture: "fr-FR");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("fr-FR", $"Commande 7 coûte {1234.5m:N2} le {_date:d}."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A culture parameter of the method wins over <see cref="LogCulture.Current"/> for the values it formats.
	/// </summary>
	[Fact]
	public void Price_WithACultureParameter_FormatsWithThatCulture()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US", logCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Price(logger, 19.99m, CultureInfo.GetCultureInfo("fr-FR"));

		// Assert
		Assert.Equal(Text("fr-FR", $"Price {19.99m:C}."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A culture parameter selects the template as well as the number format.
	/// </summary>
	[Fact]
	public void AmbientPrice_WithoutACultureParameter_SelectsTheTranslationOfTheLogCulture()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US", logCulture: "fr-FR");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.AmbientPrice(logger, 19.99m);

		// Assert
		Assert.Equal(Text("fr-FR", $"Prix {19.99m:C} (ambiant)."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// The culture is read when the log call is made, not when a provider renders the message later, possibly on another thread.
	/// </summary>
	[Fact]
	public void OrderPlaced_RenderedAfterTheCultureChanged_StillUsesTheCultureOfTheCall()
	{
		// Arrange
		DeferredLogger logger = new();
		string rendered;

		using (CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE"))
		{
			BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);
		}

		// Act
		using (CultureScope scope = new(culture: "en-US", uiCulture: "en-US"))
		{
			rendered = logger.RenderAll().Single();
		}

		// Assert
		Assert.Equal(Text("de-DE", $"Bestellung 7 kostet {1234.5m:N2} am {_date:d}."), rendered);
	}

	#endregion

	#region Structured properties

	/// <summary>
	/// <c>{OriginalFormat}</c> carries the template of the selected culture, so renderers that format from it show that language.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithAGermanTranslation_RecordsTheLocalizedTemplateAsOriginalFormat()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal("Bestellung {OrderId} kostet {Amount:N2} am {Date:d}.", logger.OnlyEntry.OriginalFormat);
	}

	/// <summary>
	/// A translation that spells a placeholder in other casing still names the structured property the way the neutral message does,
	/// because renderers such as Serilog match names case-sensitively.
	/// </summary>
	[Fact]
	public void OrderPlaced_WithADifferentlyCasedPlaceholder_UsesTheNeutralNameInOriginalFormat()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.DoesNotContain("orderid", logger.OnlyEntry.OriginalFormat, StringComparison.Ordinal);
		Assert.Contains("{OrderId}", logger.OnlyEntry.OriginalFormat, StringComparison.Ordinal);
	}

	/// <summary>
	/// Property names and values are the same in every culture; only the message and <c>{OriginalFormat}</c> change.
	/// </summary>
	[Theory]
	[InlineData("en-US")]
	[InlineData("de-DE")]
	[InlineData("de-AT")]
	[InlineData("fr-FR")]
	[InlineData("ja-JP")]
	public void OrderPlaced_InAnyCulture_KeepsPropertyNamesAndValues(string culture)
	{
		// Arrange
		using CultureScope scope = new(culture: culture, uiCulture: culture);
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal(["OrderId", "Amount", "Date", "{OriginalFormat}"], entry.Properties.Select(pair => pair.Key));
		Assert.Equal(7, entry.Property("OrderId"));
		Assert.Equal(1234.5m, entry.Property("Amount"));
		Assert.Equal(_date, entry.Property("Date"));
	}

	/// <summary>
	/// The hole names of <c>{OriginalFormat}</c> match the property names exactly, in every culture.
	/// </summary>
	[Theory]
	[InlineData("en-US")]
	[InlineData("de-DE")]
	[InlineData("de-AT")]
	[InlineData("fr-FR")]
	public void OrderPlaced_InAnyCulture_NamesEveryHoleOfOriginalFormatLikeAProperty(string culture)
	{
		// Arrange
		using CultureScope scope = new(culture: culture, uiCulture: culture);
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		HashSet<string> propertyNames = [.. entry.Properties.Select(pair => pair.Key)];
		IEnumerable<string> holeNames = System.Text.RegularExpressions.Regex
			.Matches(entry.OriginalFormat, @"\{(?<name>[^,:}]+)")
			.Select(match => match.Groups["name"].Value);
		Assert.All(holeNames, name => Assert.Contains(name, propertyNames));
	}

	/// <summary>
	/// An alignment and a format in the template are applied to the value.
	/// </summary>
	[Fact]
	public void Aligned_WithAlignmentAndFormat_PadsAndFormatsTheValue()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Aligned(logger, "ab");

		// Assert
		Assert.Equal("Aligned [      ab] [ab      ] [      ab].", logger.OnlyEntry.Message);
	}

	#endregion

	#region Values, levels, ids and exceptions

	/// <summary>
	/// Missing values render as <c>(null)</c>, as the framework's own formatter does, and collections render in brackets.
	/// </summary>
	[Fact]
	public void Nullables_WithNullValues_RendersNullText()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Nullables(logger, null, null, null);

		// Assert
		Assert.Equal("Nullable (null) (null) (null).", logger.OnlyEntry.Message);
		Assert.Null(logger.OnlyEntry.Property("Name"));
	}

	/// <summary>
	/// Values and collection items render with the captured culture.
	/// </summary>
	[Fact]
	public void Nullables_WithValues_RendersTheValuesAndTheCollection()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "ja-JP");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Nullables(logger, "x", 1234567, [1, 22, 333]);

		// Assert
		Assert.Equal(Text("de-DE", $"Nullable x {1234567} [1, 22, 333]."), logger.OnlyEntry.Message);
		Assert.Equal(1234567, logger.OnlyEntry.Property("Count"));
	}

	/// <summary>
	/// A <see cref="LogLevel"/> parameter supplies the level when the attribute does not.
	/// </summary>
	[Theory]
	[InlineData(LogLevel.Debug)]
	[InlineData(LogLevel.Critical)]
	public void Dynamic_UsesTheLevelParameter(LogLevel level)
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Dynamic(logger, level, 5);

		// Assert
		Assert.Equal(level, logger.OnlyEntry.Level);
	}

	/// <summary>
	/// A level the logger does not enable produces no entry.
	/// </summary>
	[Fact]
	public void OrderPlaced_BelowTheMinimumLevel_LogsNothing()
	{
		// Arrange
		CapturingLogger logger = new(LogLevel.Error);

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Empty(logger.Entries);
		Assert.Equal(1, logger.IsEnabledCalls);
	}

	/// <summary>
	/// <see cref="LocalizedLoggerMessageAttribute.SkipEnabledCheck"/> leaves the enabled check to the logger.
	/// </summary>
	[Fact]
	public void SkipsEnabledCheck_DoesNotAskTheLogger()
	{
		// Arrange
		CapturingLogger logger = new(LogLevel.Error);

		// Act
		BehaviorLog.SkipsEnabledCheck(logger, 1);

		// Assert
		Assert.Equal(0, logger.IsEnabledCalls);
		Assert.Single(logger.Entries);
	}

	/// <summary>
	/// The event id, event name, level and exception of the attribute reach the logger.
	/// </summary>
	[Fact]
	public void OperationFailed_PassesTheEventIdTheLevelAndTheException()
	{
		// Arrange
		CapturingLogger logger = new();
		InvalidOperationException exception = new("boom");

		// Act
		BehaviorLog.OperationFailed(logger, "sync", exception);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal(3, entry.EventId.Id);
		Assert.Equal(nameof(BehaviorLog.OperationFailed), entry.EventId.Name);
		Assert.Equal(LogLevel.Error, entry.Level);
		Assert.Same(exception, entry.Exception);
	}

	/// <summary>
	/// A <c>ref</c> and a <c>ref readonly</c> parameter are read when the method is called and stored by value: the message and the
	/// property hold the values of that moment.
	/// </summary>
	[Fact]
	public void RefValues_RenderAndStoreTheValuesAtTheTimeOfTheCall()
	{
		// Arrange
		CapturingLogger logger = new();
		int count = 5;
		string name = "disk";

		// Act
		BehaviorLog.RefValues(logger, ref count, ref name);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal("Counter is 5 and disk.", entry.Message);
		Assert.Equal(5, entry.Property("Count"));
		Assert.Equal("disk", entry.Property("Name"));
	}

	/// <summary>
	/// An explicit event name replaces the method name in the event id.
	/// </summary>
	[Fact]
	public void OrderPlaced_UsesTheExplicitEventNameAndId()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(new EventId(1, "OrderPlaced"), logger.OnlyEntry.EventId);
	}

	/// <summary>
	/// A method with no explicit id gets the same id the framework's generator derives from the method name, so converting a method keeps its id.
	/// </summary>
	[Fact]
	public void Greeting_DerivesTheSameEventIdAsTheFrameworkGenerator()
	{
		// Arrange
		CapturingLogger ours = new();
		CapturingLogger theirs = new();

		// Act
		BehaviorLog.Greeting(ours, "x");
		FrameworkTwinLog.Greeting(theirs, "x");

		// Assert
		Assert.Equal(theirs.OnlyEntry.EventId, ours.OnlyEntry.EventId);
		Assert.NotEqual(0, ours.OnlyEntry.EventId.Id);
	}

	/// <summary>
	/// The derived id is the same for a method without parameters.
	/// </summary>
	[Fact]
	public void Plain_DerivesTheSameEventIdAsTheFrameworkGenerator()
	{
		// Arrange
		CapturingLogger ours = new();
		CapturingLogger theirs = new();

		// Act
		BehaviorLog.Plain(ours);
		FrameworkTwinLog.Plain(theirs);

		// Assert
		Assert.Equal(theirs.OnlyEntry.EventId, ours.OnlyEntry.EventId);
	}

	#endregion

	#region Shapes

	/// <summary>
	/// A method on a type with an <see cref="ILogger"/> field logs through that field.
	/// </summary>
	[Fact]
	public void FieldLogger_LogsThroughTheField()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		new FieldLogger(logger).Write(4);

		// Assert
		Assert.Equal("Field logger wrote 4.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A method on a type with a primary-constructor logger parameter logs through that parameter.
	/// </summary>
	[Fact]
	public void PrimaryConstructorLogger_LogsThroughTheParameter()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		new PrimaryConstructorLogger(logger).Write(4);

		// Assert
		Assert.Equal("Primary constructor logger wrote 4.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A method in a nested generic type works.
	/// </summary>
	[Fact]
	public void NestedGenericLog_Works()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		OuterLog.InnerLog<Guid>.Write(logger, Guid.Empty);

		// Assert
		Assert.Equal($"Nested value {Guid.Empty}.", logger.OnlyEntry.Message);
	}

	#endregion

	/// <summary>
	/// A logger that keeps what it is given and renders it later, the way a batching sink does.
	/// </summary>
	private sealed class DeferredLogger : ILogger
	{
		private readonly List<Func<string>> _renderers = [];

		public IEnumerable<string> RenderAll() => _renderers.Select(render => render());

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> _renderers.Add(() => formatter(state, exception));
	}
}
