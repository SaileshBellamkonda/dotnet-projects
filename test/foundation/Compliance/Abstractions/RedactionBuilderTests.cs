// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Compliance;

/// <summary>
/// Unit tests for <see cref="RedactionBuilderExtensions"/>: registering the GoldBull redactors with <c>AddRedaction</c>
/// and resolving them from a built service provider.
/// </summary>
/// <remarks>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Every taxonomy value resolves to the right redactor and masks as the adapters expect</item>
///   <item>The fallback for an unknown or combined classification</item>
///   <item>The builder is returned for chaining and argument validation</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class RedactionBuilderTests
{
	private static ServiceProvider BuildProvider(Action<IRedactionBuilder>? configureBefore = null)
	{
		ServiceCollection services = new();

		_ = services.AddRedaction(builder =>
		{
			configureBefore?.Invoke(builder);
			_ = builder.AddRedactors();
		});

		return services.BuildServiceProvider();
	}

	#region Resolution

	/// <summary>
	/// Verifies that the email address classification resolves to the email mask redactor.
	/// </summary>
	[Fact]
	public void GetRedactor_ForTheEmailAddressClassification_ResolvesTheEmailMaskRedactor()
	{
		// Arrange
		using ServiceProvider services = BuildProvider();
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.EmailAddress));

		// Assert
		Assert.IsType<EmailMaskRedactor>(redactor);
	}

	/// <summary>
	/// Verifies that the phone number classification resolves to the tail mask redactor.
	/// </summary>
	[Fact]
	public void GetRedactor_ForThePhoneNumberClassification_ResolvesTheTailMaskRedactor()
	{
		// Arrange
		using ServiceProvider services = BuildProvider();
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.PhoneNumber));

		// Assert
		Assert.IsType<TailMaskRedactor>(redactor);
	}

	/// <summary>
	/// Verifies that the identifier classification resolves to the identifier mask redactor.
	/// </summary>
	[Fact]
	public void GetRedactor_ForTheIdentifierClassification_ResolvesTheIdentifierMaskRedactor()
	{
		// Arrange
		using ServiceProvider services = BuildProvider();
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.Identifier));

		// Assert
		Assert.IsType<IdentifierMaskRedactor>(redactor);
	}

	/// <summary>
	/// Verifies that the webhook URL classification resolves to a redactor that keeps nothing of the URL.
	/// </summary>
	[Fact]
	public void GetRedactor_ForTheWebhookUrlClassification_ResolvesARedactorThatErasesTheUrl()
	{
		// Arrange
		using ServiceProvider services = BuildProvider();
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.WebhookUrl));

		// Assert
		Assert.Equal(string.Empty, redactor.Redact("https://example.com/webhook/T000/B000/XXXX"));
	}

	/// <summary>
	/// Verifies that the resolved redactors mask as the adapters expect.
	/// </summary>
	/// <param name="taxonomyValue">The name of the GoldBull taxonomy value.</param>
	/// <param name="value">The value to redact.</param>
	/// <param name="expected">The expected redacted value.</param>
	[Theory]
	[InlineData("PhoneNumber", "+12025551234", "********1234")] // Phone number
	[InlineData("PhoneNumber", "123", "***")] // Short phone number
	[InlineData("Identifier", "C1234567890", "*********90")] // Channel id: a quarter of the length stays visible
	[InlineData("Identifier", "u1", "**")] // Short recipient id
	[InlineData("WebhookUrl", "https://example.com/webhook/T000/B000/XXXX", "")] // Webhook URL: erased
	[InlineData("EmailAddress", "jsmith@example.com", "j*****@example.com")] // Email address
	[InlineData("EmailAddress", "notanemail", "**********")] // No at sign
	public void Redact_ThroughTheResolvedProvider_MasksLikeTheLegacyHelpers(string taxonomyValue, string value, string expected)
	{
		// Arrange
		using ServiceProvider services = BuildProvider();
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();
		DataClassification classification = new(Taxonomy.NAME, taxonomyValue);

		// Act
		string? redacted = provider.Redact(classification, value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies that the container hands out one redactor instance per classification across calls.
	/// </summary>
	[Fact]
	public void GetRedactor_CalledTwice_ReturnsTheSameInstance()
	{
		// Arrange
		using ServiceProvider services = BuildProvider();
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();
		DataClassificationSet email = new(Taxonomy.EmailAddress);

		// Act
		Redactor first = provider.GetRedactor(email);
		Redactor second = provider.GetRedactor(email);

		// Assert
		Assert.Same(first, second);
	}

	#endregion

	#region Fallback

	/// <summary>
	/// Verifies that an unknown classification gets the library's default fallback, the erasing redactor, because
	/// <see cref="RedactionBuilderExtensions.AddRedactors(IRedactionBuilder)"/> leaves the fallback alone.
	/// </summary>
	[Fact]
	public void GetRedactor_ForAnUnknownClassification_ResolvesTheLibraryFallback()
	{
		// Arrange
		using ServiceProvider services = BuildProvider();
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(new DataClassification("Other", "X")));

		// Assert
		Assert.IsType<ErasingRedactor>(redactor);
		Assert.Equal(string.Empty, redactor.Redact("secret"));
	}

	/// <summary>
	/// Verifies that a combined set also gets the library's fallback.
	/// </summary>
	[Fact]
	public void GetRedactor_ForACombinedSet_ResolvesTheLibraryFallback()
	{
		// Arrange
		using ServiceProvider services = BuildProvider();
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(Taxonomy.PhoneNumber, Taxonomy.EmailAddress));

		// Assert
		Assert.IsType<ErasingRedactor>(redactor);
	}

	/// <summary>
	/// Verifies that a fallback the application configured before the call is kept.
	/// </summary>
	[Fact]
	public void AddRedactors_AfterConfiguringAFallback_KeepsThatFallback()
	{
		// Arrange
		using ServiceProvider services = BuildProvider(builder => builder.SetFallbackRedactor<TailMaskRedactor>());
		IRedactorProvider provider = services.GetRequiredService<IRedactorProvider>();

		// Act
		Redactor redactor = provider.GetRedactor(new DataClassificationSet(new DataClassification("Other", "X")));

		// Assert
		Assert.IsType<TailMaskRedactor>(redactor);
	}

	#endregion

	#region Chaining and argument validation

	/// <summary>
	/// Verifies that the method returns the builder it was called on, so calls can be chained.
	/// </summary>
	[Fact]
	public void AddRedactors_ReturnsTheSameBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		IRedactionBuilder? configured = null;
		IRedactionBuilder? returned = null;

		// Act
		_ = services.AddRedaction(builder =>
		{
			configured = builder;
			returned = builder.AddRedactors();
		});

		// Assert
		Assert.NotNull(configured);
		Assert.Same(configured, returned);
	}

	/// <summary>
	/// Verifies that a null builder throws <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void AddRedactors_WithANullBuilder_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => RedactionBuilderExtensions.AddRedactors(null!));

		// Assert
		Assert.Equal("builder", exception.ParamName);
	}

	#endregion
}
