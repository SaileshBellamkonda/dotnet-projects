// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Unit tests for <see cref="RedactorProviderExtensions"/>: redacting a string through a provider in one call.
/// </summary>
/// <remarks>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Masking each taxonomy classification and erasing an unknown one</item>
///   <item>Null values</item>
///   <item>Delegation to the provider's redactor</item>
///   <item>Argument validation</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class RedactorProviderExtensionsTests
{
	#region Redaction

	/// <summary>
	/// Verifies that a value is masked by the redactor the provider selects for its classification.
	/// </summary>
	/// <param name="taxonomyValue">The name of the GoldBull taxonomy value.</param>
	/// <param name="value">The value to redact.</param>
	/// <param name="expected">The expected redacted value.</param>
	[Theory]
	[InlineData("PhoneNumber", "+12025551234", "********1234")] // Tail mask
	[InlineData("Identifier", "C1234567890", "*********90")] // Identifier mask
	[InlineData("WebhookUrl", "https://example.com/webhook/T000/B000/XXXX", "")] // Erased
	[InlineData("EmailAddress", "jsmith@example.com", "j*****@example.com")] // Email mask
	[InlineData("EmailAddress", "notanemail", "**********")] // Email mask without an at sign
	public void Redact_WithAKnownClassification_MasksTheValue(string taxonomyValue, string value, string expected)
	{
		// Arrange
		DataClassification classification = new(Taxonomy.NAME, taxonomyValue);

		// Act
		string? redacted = RedactorProvider.Default.Redact(classification, value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies that a value with an unknown classification is erased: the result is the empty string, not the value.
	/// </summary>
	[Fact]
	public void Redact_WithAnUnknownClassification_ReturnsAnEmptyString()
	{
		// Arrange
		DataClassification classification = new("Other", "X");

		// Act
		string? redacted = RedactorProvider.Default.Redact(classification, "secret");

		// Assert
		Assert.Equal(string.Empty, redacted);
	}

	/// <summary>
	/// Verifies that an empty value is redacted to an empty string.
	/// </summary>
	[Fact]
	public void Redact_WithAnEmptyValue_ReturnsAnEmptyString()
	{
		// Act
		string? redacted = RedactorProvider.Default.Redact(Taxonomy.PhoneNumber, string.Empty);

		// Assert
		Assert.Equal(string.Empty, redacted);
	}

	/// <summary>
	/// Verifies that the redaction works through the interface type, as a component that takes an <see cref="IRedactorProvider"/> uses it.
	/// </summary>
	[Fact]
	public void Redact_OnAnInterfaceTypedProvider_MasksTheValue()
	{
		// Arrange
		IRedactorProvider provider = RedactorProvider.Default;

		// Act
		string? redacted = provider.Redact(Taxonomy.PhoneNumber, "+14155550123");

		// Assert
		Assert.Equal("********0123", redacted);
	}

	#endregion

	#region Null values

	/// <summary>
	/// Verifies that a null value stays null for every classification, known or not.
	/// </summary>
	/// <param name="taxonomyName">The taxonomy name.</param>
	/// <param name="valueName">The value name.</param>
	[Theory]
	[InlineData("GoldBull", "PhoneNumber")] // Tail mask
	[InlineData("GoldBull", "EmailAddress")] // Email mask
	[InlineData("Other", "X")] // Erased
	public void Redact_WithANullValue_ReturnsNull(string taxonomyName, string valueName)
	{
		// Arrange
		DataClassification classification = new(taxonomyName, valueName);

		// Act
		string? redacted = RedactorProvider.Default.Redact(classification, null);

		// Assert
		Assert.Null(redacted);
	}

	#endregion

	#region Delegation

	/// <summary>
	/// Verifies that the extension delegates to the provider's redactor: a provider that does not redact returns the value as it is.
	/// </summary>
	[Fact]
	public void Redact_WithAProviderThatDoesNotRedact_ReturnsTheValueUnchanged()
	{
		// Act
		string? redacted = NullRedactorProvider.Instance.Redact(Taxonomy.PhoneNumber, "+12025551234");

		// Assert
		Assert.Equal("+12025551234", redacted);
	}

	#endregion

	#region Argument validation

	/// <summary>
	/// Verifies that a null provider throws <see cref="ArgumentNullException"/>, even for a null value.
	/// </summary>
	/// <param name="value">The value to redact.</param>
	[Theory]
	[InlineData("+12025551234")] // A value
	[InlineData(null)] // No value
	public void Redact_WithANullProvider_ThrowsArgumentNullException(string? value)
	{
		// Arrange
		IRedactorProvider provider = null!;

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.Redact(Taxonomy.PhoneNumber, value));

		// Assert
		Assert.Equal("provider", exception.ParamName);
	}

	#endregion
}
