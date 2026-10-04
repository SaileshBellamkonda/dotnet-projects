// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.CodeTools.Logging;

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// End-to-end tests of log methods whose attributes carry no message: <see cref="ResxNeutralLog"/> and the resource files
/// <c>Neutral/Texts.resx</c>, <c>Neutral/Texts.de.resx</c> and <c>Other/Whatever.fr-FR.resx</c> are compiled together with this
/// class by the real compiler, so these tests run the generated code.
/// </summary>
/// <remarks>
/// <para>
/// None of the files is named after the logging type or after any pattern but "the last dotted segment is the culture": the
/// neutral text is in a file with no culture, the translations in files that happen to end in one.
/// </para>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>The neutral text read from a resource file</item>
///   <item>Translations from files with arbitrary names, and the fall-back chain</item>
///   <item>Structured properties and the <c>{OriginalFormat}</c> template of a text that came from a resource file</item>
/// </list>
/// </para>
/// </remarks>
[Collection(LogCultureCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResxNeutralBehaviorTests
{
	private static readonly DateTime _date = new(2026, 10, 29, 8, 30, 0, DateTimeKind.Unspecified);

	private static string Text(string culture, FormattableString text) => text.ToString(CultureInfo.GetCultureInfo(culture));

	#region The neutral text

	/// <summary>
	/// A culture without a translation gets the text of the file without a culture.
	/// </summary>
	[Fact]
	public void OrderShipped_WithoutATranslation_UsesTheNeutralTextOfTheResxFile()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "ja-JP");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OrderShipped(logger, 7, "DHL");

		// Assert
		Assert.Equal("Order 7 was shipped by DHL.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// The entry of a method with its own resource key is found under that key, not under the type and method name.
	/// </summary>
	[Fact]
	public void Greeting_WithACustomResourceKey_UsesTheEntryOfThatKey()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.Greeting(logger, "Ann");

		// Assert
		Assert.Equal("Hello Ann!", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// Formats of the placeholders in a resource text are applied with the culture of the values.
	/// </summary>
	[Fact]
	public void OrderTotal_FormatsTheValuesWithTheCurrentCulture()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OrderTotal(logger, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("en-US", $"Total {1234.5m:C} on {_date:d}."), logger.OnlyEntry.Message);
	}

	/// <summary>
	/// An exception parameter is the exception of the entry even though the text never names it.
	/// </summary>
	[Fact]
	public void Failed_PassesTheExceptionAlong()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();
		InvalidOperationException exception = new("boom");

		// Act
		ResxNeutralLog.Failed(logger, "save", exception);

		// Assert
		Assert.Equal("Operation save failed.", logger.OnlyEntry.Message);
		Assert.Same(exception, logger.OnlyEntry.Exception);
		Assert.Equal(LogLevel.Error, logger.OnlyEntry.Level);
	}

	#endregion

	#region Translations and the fall-back chain

	/// <summary>
	/// A German UI culture renders the text of <c>Texts.de.resx</c>, the sibling of the neutral file.
	/// </summary>
	[Fact]
	public void OrderShipped_WithAGermanUiCulture_UsesTheGermanFile()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OrderShipped(logger, 7, "DHL");

		// Assert
		Assert.Equal("Bestellung 7 wurde von DHL versendet.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A translation in a file with an arbitrary name, in another folder, is found by its culture alone.
	/// </summary>
	[Fact]
	public void OrderShipped_WithAFrenchUiCulture_UsesTheFileWithAnArbitraryName()
	{
		// Arrange
		using CultureScope scope = new(culture: "fr-FR", uiCulture: "fr-FR");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OrderShipped(logger, 7, "DHL");

		// Assert
		Assert.Equal("La commande 7 a été expédiée par DHL.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A regional culture with no file of its own for this type falls back to the language.
	/// </summary>
	[Theory]
	[InlineData("de-AT")]
	[InlineData("de-CH")]
	public void OrderShipped_WithARegionalGermanCulture_FallsBackToGerman(string culture)
	{
		// Arrange
		using CultureScope scope = new(culture: culture, uiCulture: culture);
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OrderShipped(logger, 7, "DHL");

		// Assert
		Assert.Equal("Bestellung 7 wurde von DHL versendet.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A translation may name the placeholders in other casing and put them in another order.
	/// </summary>
	[Fact]
	public void StockLow_WithAGermanTranslation_ReordersThePlaceholders()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.StockLow(logger, "bolts", 3);

		// Assert
		Assert.Equal("Von bolts sind nur noch 3 übrig.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A method that has no entry in a culture's file renders the neutral text in that culture.
	/// </summary>
	[Theory]
	[InlineData("fr-FR")]
	[InlineData("ja-JP")]
	public void StockLow_WithoutAnEntryInTheCulturesFile_UsesTheNeutralText(string culture)
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: culture);
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.StockLow(logger, "bolts", 3);

		// Assert
		Assert.Equal("Only 3 of bolts left.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A method with no translation at all renders the neutral text in every culture.
	/// </summary>
	[Theory]
	[InlineData("en-US")]
	[InlineData("de-DE")]
	[InlineData("fr-FR")]
	public void OnlyNeutral_InAnyCulture_UsesTheNeutralText(string culture)
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: culture);
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OnlyNeutral(logger, 4);

		// Assert
		Assert.Equal("4 items have no translation.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// The translations of two files in different folders are merged: German from one file, French from the other, for the same method.
	/// </summary>
	[Fact]
	public void Greeting_InGermanAndFrench_UsesTheTranslationOfEachFile()
	{
		// Arrange
		CapturingLogger german = new();
		CapturingLogger french = new();

		// Act
		using (CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE"))
		{
			ResxNeutralLog.Greeting(german, "Ann");
		}

		using (CultureScope scope = new(culture: "fr-FR", uiCulture: "fr-FR"))
		{
			ResxNeutralLog.Greeting(french, "Ann");
		}

		// Assert
		Assert.Equal("Hallo Ann!", german.OnlyEntry.Message);
		Assert.Equal("Bonjour Ann !", french.OnlyEntry.Message);
	}

	/// <summary>
	/// Values are formatted with the current culture while the template is chosen by the UI culture.
	/// </summary>
	[Fact]
	public void OrderTotal_WithAGermanUiCultureAndAFrenchCulture_FormatsTheValuesInFrench()
	{
		// Arrange
		using CultureScope scope = new(culture: "fr-FR", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OrderTotal(logger, 1234.5m, _date);

		// Assert
		Assert.Equal(Text("fr-FR", $"Summe {1234.5m:C} am {_date:d}."), logger.OnlyEntry.Message);
	}

	#endregion

	#region Structured data

	/// <summary>
	/// <c>{OriginalFormat}</c> carries the resource text of the neutral file.
	/// </summary>
	[Fact]
	public void OrderShipped_InTheNeutralCulture_RecordsTheResxTextAsOriginalFormat()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OrderShipped(logger, 7, "DHL");

		// Assert
		Assert.Equal("Order {OrderId} was shipped by {Carrier}.", logger.OnlyEntry.OriginalFormat);
	}

	/// <summary>
	/// A translation that spells the placeholders in other casing still records them the way the neutral text spells them, and the
	/// properties are named after the neutral text, not after the parameters.
	/// </summary>
	[Fact]
	public void StockLow_InGerman_NamesPropertiesAndOriginalFormatAfterTheNeutralText()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.StockLow(logger, "bolts", 3);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal("Von {Item} sind nur noch {Remaining} übrig.", entry.OriginalFormat);
		Assert.Equal(["Item", "Remaining", "{OriginalFormat}"], entry.Properties.Select(pair => pair.Key));
		Assert.Equal("bolts", entry.Property("Item"));
		Assert.Equal(3, entry.Property("Remaining"));
	}

	/// <summary>
	/// Property names and values are the same in every culture; only the message and <c>{OriginalFormat}</c> change.
	/// </summary>
	[Theory]
	[InlineData("en-US")]
	[InlineData("de-DE")]
	[InlineData("de-AT")]
	[InlineData("fr-FR")]
	public void OrderShipped_InAnyCulture_KeepsPropertyNamesAndValues(string culture)
	{
		// Arrange
		using CultureScope scope = new(culture: culture, uiCulture: culture);
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.OrderShipped(logger, 7, "DHL");

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal(["OrderId", "Carrier", "{OriginalFormat}"], entry.Properties.Select(pair => pair.Key));
		Assert.Equal(7, entry.Property("OrderId"));
		Assert.Equal("DHL", entry.Property("Carrier"));
	}

	/// <summary>
	/// The level, the event name and the derived event id of a method with no message are those of its attribute.
	/// </summary>
	[Fact]
	public void StockLow_UsesTheLevelAndTheEventNameOfItsAttribute()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		ResxNeutralLog.StockLow(logger, "bolts", 3);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Equal("StockLow", entry.EventId.Name);
		Assert.Equal(LogMethodParser.ComputeEventId("StockLow"), entry.EventId.Id);
	}

	#endregion
}
