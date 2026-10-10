// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Unit tests for <see cref="RedactorProvider"/>: the mapping from classifications to redactors and its fail-closed fallback.
/// </summary>
/// <remarks>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Each taxonomy classification maps to its redactor</item>
///   <item>Unknown and combined classifications are erased</item>
///   <item>The shared <see cref="RedactorProvider.Default"/> instance</item>
///   <item>Argument validation</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class RedactorProviderTests
{
	#region Taxonomy classifications

	/// <summary>
	/// Verifies that the email address classification maps to the email mask redactor.
	/// </summary>
	[Fact]
	public void GetRedactor_WithTheEmailAddressClassification_ReturnsTheEmailMaskRedactor()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.EmailAddress));

		// Assert
		Assert.IsType<EmailMaskRedactor>(redactor);
	}

	/// <summary>
	/// Verifies that the phone number classification maps to the tail mask redactor.
	/// </summary>
	[Fact]
	public void GetRedactor_WithThePhoneNumberClassification_ReturnsTheTailMaskRedactor()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.PhoneNumber));

		// Assert
		Assert.IsType<TailMaskRedactor>(redactor);
	}

	/// <summary>
	/// Verifies that the identifier classification maps to the tail mask redactor.
	/// </summary>
	[Fact]
	public void GetRedactor_WithTheIdentifierClassification_ReturnsTheIdentifierMaskRedactor()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.Identifier));

		// Assert
		Assert.IsType<IdentifierMaskRedactor>(redactor);
	}

	/// <summary>
	/// Verifies that the webhook URL classification maps to the tail mask redactor.
	/// </summary>
	[Fact]
	public void GetRedactor_WithTheWebhookUrlClassification_ReturnsARedactorThatErasesTheUrl()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.WebhookUrl));

		// Assert
		Assert.Equal(string.Empty, redactor.Redact("https://example.com/webhook/T000/B000/XXXX"));
	}

	/// <summary>
	/// Verifies that a classification set built from an equal classification, not the taxonomy's own instance, maps the same way.
	/// </summary>
	[Fact]
	public void GetRedactor_WithAnEqualClassificationBuiltByHand_ReturnsTheSameKindOfRedactor()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(new DataClassification("GoldBull", "EmailAddress")));

		// Assert
		Assert.IsType<EmailMaskRedactor>(redactor);
	}

	/// <summary>
	/// Verifies that the provider hands out one instance of each redactor, not a new one per call.
	/// </summary>
	[Fact]
	public void GetRedactor_CalledTwiceForTheSameClassification_ReturnsTheSameInstance()
	{
		// Arrange
		RedactorProvider provider = new();
		DataClassificationSet phone = new(Taxonomy.PhoneNumber);

		// Act
		Redactor first = provider.GetRedactor(phone);
		Redactor second = provider.GetRedactor(phone);

		// Assert
		Assert.Same(first, second);
	}

	/// <summary>
	/// Verifies that each classification keeps getting the same redactor instance, and that the unknown ones share the erasing redactor.
	/// </summary>
	[Fact]
	public void GetRedactor_ForTheWebhookUrlAndAnUnknownClassification_ReturnsTheSharedErasingInstance()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor webhook = provider.GetRedactor(new DataClassificationSet(Taxonomy.WebhookUrl));
		Redactor unknown = provider.GetRedactor(new DataClassificationSet(new DataClassification("Other", "X")));

		// Assert
		Assert.Same(webhook, unknown);
		Assert.NotSame(provider.GetRedactor(new DataClassificationSet(Taxonomy.PhoneNumber)), provider.GetRedactor(new DataClassificationSet(Taxonomy.Identifier)));
	}

	/// <summary>
	/// Verifies that the redactors the provider returns mask as the adapters expect.
	/// </summary>
	/// <param name="taxonomyValue">The name of the taxonomy value.</param>
	/// <param name="value">The value to redact.</param>
	/// <param name="expected">The expected redacted value.</param>
	[Theory]
	[InlineData("PhoneNumber", "+12025551234", "********1234")] // Phone number
	[InlineData("Identifier", "user-1234567890", "************890")] // Identifier: a quarter of the length stays visible
	[InlineData("WebhookUrl", "https://example.com/webhook/T000/B000/XXXX", "")] // Webhook URL: erased
	[InlineData("EmailAddress", "jsmith@example.com", "j*****@example.com")] // Email address
	public void GetRedactor_ThenRedact_ReturnsTheLegacyMask(string taxonomyValue, string value, string expected)
	{
		// Arrange
		RedactorProvider provider = new();
		DataClassification classification = new(Taxonomy.NAME, taxonomyValue);

		// Act
		string redacted = provider.GetRedactor(new DataClassificationSet(classification)).Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	#endregion

	#region Fail-closed fallback

	/// <summary>
	/// Verifies that a classification the provider does not know is erased completely rather than passed through.
	/// </summary>
	[Fact]
	public void GetRedactor_WithAnUnknownClassification_ReturnsAnErasingRedactor()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(new DataClassification("Other", "X")));

		// Assert
		Assert.IsType<EraseRedactor>(redactor);
		Assert.Equal(string.Empty, redactor.Redact("secret"));
	}

	/// <summary>
	/// Verifies that a value name of the taxonomy under a different taxonomy name is unknown.
	/// </summary>
	[Fact]
	public void GetRedactor_WithTheRightValueNameInAnotherTaxonomy_ReturnsAnErasingRedactor()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(new DataClassification("Other", "PhoneNumber")));

		// Assert
		Assert.Equal(string.Empty, redactor.Redact("+12025551234"));
	}

	/// <summary>
	/// Verifies that an unknown value name inside the GoldBull taxonomy is unknown.
	/// </summary>
	[Fact]
	public void GetRedactor_WithAnUnknownValueInTheTaxonomy_ReturnsAnErasingRedactor()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(new DataClassification(Taxonomy.NAME, "SocialSecurityNumber")));

		// Assert
		Assert.Equal(string.Empty, redactor.Redact("123-45-6789"));
	}

	/// <summary>
	/// Verifies that the built-in none and unknown classifications are erased too: the provider maps only what it was written for.
	/// </summary>
	[Fact]
	public void GetRedactor_WithTheNoneAndUnknownClassifications_ReturnsAnErasingRedactor()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		Redactor none = provider.GetRedactor(new DataClassificationSet(DataClassification.None));
		Redactor unknown = provider.GetRedactor(new DataClassificationSet(DataClassification.Unknown));

		// Assert
		Assert.Equal(string.Empty, none.Redact("secret"));
		Assert.Equal(string.Empty, unknown.Redact("secret"));
	}

	/// <summary>
	/// Verifies that a set of two classifications is erased, because no single mask is right for both.
	/// </summary>
	[Fact]
	public void GetRedactor_WithACombinedSet_ReturnsAnErasingRedactor()
	{
		// Arrange
		RedactorProvider provider = new();
		DataClassificationSet combined = new(Taxonomy.PhoneNumber, Taxonomy.EmailAddress);

		// Act
		Redactor redactor = provider.GetRedactor(combined);

		// Assert
		Assert.IsType<EraseRedactor>(redactor);
		Assert.Equal(string.Empty, redactor.Redact("secret"));
	}

	/// <summary>
	/// Verifies that the erasing redactor writes nothing and reports an erased length of zero for any input.
	/// </summary>
	[Fact]
	public void GetRedactor_ForAnUnknownClassification_ErasesToZeroLength()
	{
		// Arrange
		RedactorProvider provider = new();
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(new DataClassification("Other", "X")));
		char[] destination = new char[10];
		Array.Fill(destination, '#');

		// Act
		int length = redactor.GetRedactedLength("secret");
		int written = redactor.Redact("secret".AsSpan(), destination);

		// Assert
		Assert.Equal(0, length);
		Assert.Equal(0, written);
		Assert.All(destination, character => Assert.Equal('#', character));
	}

	#endregion

	#region Default instance

	/// <summary>
	/// Verifies that <see cref="RedactorProvider.Default"/> is a singleton.
	/// </summary>
	[Fact]
	public void Default_CalledTwice_ReturnsTheSameInstance()
	{
		// Act
		RedactorProvider first = RedactorProvider.Default;
		RedactorProvider second = RedactorProvider.Default;

		// Assert
		Assert.NotNull(first);
		Assert.Same(first, second);
	}

	/// <summary>
	/// Verifies that the default provider maps the taxonomy like a new provider does.
	/// </summary>
	[Fact]
	public void Default_MapsTheTaxonomyLikeANewProvider()
	{
		// Act
		string phone = RedactorProvider.Default.GetRedactor(new DataClassificationSet(Taxonomy.PhoneNumber)).Redact("+12025551234");
		string email = RedactorProvider.Default.GetRedactor(new DataClassificationSet(Taxonomy.EmailAddress)).Redact("jsmith@example.com");

		// Assert
		Assert.Equal("********1234", phone);
		Assert.Equal("j*****@example.com", email);
	}

	/// <summary>
	/// Verifies that the provider can be used through the <see cref="IRedactorProvider"/> interface.
	/// </summary>
	[Fact]
	public void Provider_IsAnIRedactorProvider()
	{
		// Act
		IRedactorProvider provider = Assert.IsAssignableFrom<IRedactorProvider>(RedactorProvider.Default);

		// Assert
		Assert.IsType<IdentifierMaskRedactor>(provider.GetRedactor(new DataClassificationSet(Taxonomy.Identifier)));
	}

	#endregion

	#region Argument validation

	/// <summary>
	/// Verifies that a null classification set throws <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void GetRedactor_WithANullSet_ThrowsArgumentNullException()
	{
		// Arrange
		RedactorProvider provider = new();

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.GetRedactor(null!));

		// Assert
		Assert.Equal("classifications", exception.ParamName);
	}

	#endregion
}
