// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// End-to-end tests of redaction of classified parameters: the raw value must never reach the logger.
/// </summary>
[Collection(LogCultureCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClassificationBehaviorTests
{
	private const string PHONE = "+14155550123";
	private const string EMAIL = "jane.doe@example.com";

	/// <summary>
	/// Classified values are masked by the redactor registered for their classification.
	/// </summary>
	[Fact]
	public void Classified_MasksTheValuesInTheMessage()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Classified(logger, PHONE, EMAIL, RedactorProvider.Default);

		// Assert
		Assert.Equal("Call ********0123 mail j*******@example.com.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// The structured properties carry the masked values too, so a structured sink never sees the raw ones.
	/// </summary>
	[Fact]
	public void Classified_MasksTheValuesInTheProperties()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Classified(logger, PHONE, EMAIL, RedactorProvider.Default);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal("********0123", entry.Property("Phone"));
		Assert.Equal("j*******@example.com", entry.Property("Email"));
		Assert.DoesNotContain(entry.Properties, pair => pair.Value is string text && (text.Contains(PHONE, StringComparison.Ordinal) || text.Contains(EMAIL, StringComparison.Ordinal)));
	}

	/// <summary>
	/// Redaction applies in every language, because it runs before the template is chosen.
	/// </summary>
	[Fact]
	public void Classified_InGerman_StillMasks()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Classified(logger, PHONE, EMAIL, RedactorProvider.Default);

		// Assert
		Assert.Equal("Anruf ********0123 Post j*******@example.com.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A missing value stays missing and renders as <c>(null)</c>.
	/// </summary>
	[Fact]
	public void Classified_WithANullValue_RendersNullText()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Classified(logger, PHONE, null, RedactorProvider.Default);

		// Assert
		Assert.Equal("Call ********0123 mail (null).", logger.OnlyEntry.Message);
		Assert.Null(logger.OnlyEntry.Property("Email"));
	}

	/// <summary>
	/// Without a redactor provider the value is erased rather than logged raw.
	/// </summary>
	[Fact]
	public void Classified_WithoutAProvider_ErasesTheValues()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Classified(logger, PHONE, EMAIL, null);

		// Assert
		Assert.Equal("Call  mail .", logger.OnlyEntry.Message);
		Assert.Equal(string.Empty, logger.OnlyEntry.Property("Phone"));
	}

	/// <summary>
	/// A classified nullable value type is redacted when it has a value and stays missing otherwise.
	/// </summary>
	[Theory]
	[InlineData(12345, "Optional ****5.")]
	[InlineData(null, "Optional (null).")]
	public void ClassifiedNullable_RedactsOnlyAValue(int? id, string expected)
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.ClassifiedNullable(logger, id, RedactorProvider.Default);

		// Assert
		Assert.Equal(expected, logger.OnlyEntry.Message);
	}

	/// <summary>
	/// A type can supply the redactor provider through a field instead of a parameter.
	/// </summary>
	[Fact]
	public void FieldProviderLogger_RedactsThroughTheField()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		new FieldProviderLogger(logger, RedactorProvider.Default).Write(PHONE);

		// Assert
		Assert.Equal("Phone ********0123.", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// The redactor is not asked when the level is disabled, so a disabled message costs no redaction.
	/// </summary>
	[Fact]
	public void Classified_BelowTheMinimumLevel_DoesNotRedact()
	{
		// Arrange
		CapturingLogger logger = new(LogLevel.Error);
		CountingRedactorProvider provider = new();

		// Act
		BehaviorLog.Classified(logger, PHONE, EMAIL, provider);

		// Assert
		Assert.Equal(0, provider.Requests);
	}

	private sealed class CountingRedactorProvider : IRedactorProvider
	{
		public int Requests { get; private set; }

		public Redactor GetRedactor(DataClassificationSet classifications)
		{
			Requests++;

			return RedactorProvider.Default.GetRedactor(classifications);
		}
	}
}
