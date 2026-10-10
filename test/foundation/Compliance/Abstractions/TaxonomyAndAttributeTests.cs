// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Compliance;

/// <summary>
/// Unit tests for <see cref="Taxonomy"/> and the four data classification attributes built on it.
/// </summary>
/// <remarks>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>The taxonomy name and each classification's taxonomy and value names</item>
///   <item>Each attribute carries its classification</item>
///   <item>Attribute usage, sealing and reflection round trip</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class TaxonomyAndAttributeTests
{
	#region Taxonomy

	/// <summary>
	/// Verifies that the taxonomy name is <c>GoldBull</c>.
	/// </summary>
	[Fact]
	public void Name_IsGoldBull()
	{
		// Assert
		Assert.Equal("GoldBull", Taxonomy.NAME);
	}

	/// <summary>
	/// Verifies that the phone number classification belongs to the GoldBull taxonomy under its own value name.
	/// </summary>
	[Fact]
	public void PhoneNumber_HasTheTaxonomyAndItsOwnValueName()
	{
		// Act
		DataClassification classification = Taxonomy.PhoneNumber;

		// Assert
		Assert.Equal("GoldBull", classification.TaxonomyName);
		Assert.Equal("PhoneNumber", classification.Value);
	}

	/// <summary>
	/// Verifies that the email address classification belongs to the GoldBull taxonomy under its own value name.
	/// </summary>
	[Fact]
	public void EmailAddress_HasTheTaxonomyAndItsOwnValueName()
	{
		// Act
		DataClassification classification = Taxonomy.EmailAddress;

		// Assert
		Assert.Equal("GoldBull", classification.TaxonomyName);
		Assert.Equal("EmailAddress", classification.Value);
	}

	/// <summary>
	/// Verifies that the identifier classification belongs to the GoldBull taxonomy under its own value name.
	/// </summary>
	[Fact]
	public void Identifier_HasTheTaxonomyAndItsOwnValueName()
	{
		// Act
		DataClassification classification = Taxonomy.Identifier;

		// Assert
		Assert.Equal("GoldBull", classification.TaxonomyName);
		Assert.Equal("Identifier", classification.Value);
	}

	/// <summary>
	/// Verifies that the webhook URL classification belongs to the GoldBull taxonomy under its own value name.
	/// </summary>
	[Fact]
	public void WebhookUrl_HasTheTaxonomyAndItsOwnValueName()
	{
		// Act
		DataClassification classification = Taxonomy.WebhookUrl;

		// Assert
		Assert.Equal("GoldBull", classification.TaxonomyName);
		Assert.Equal("WebhookUrl", classification.Value);
	}

	/// <summary>
	/// Verifies that the four classifications are different from each other.
	/// </summary>
	[Fact]
	public void Classifications_AreDistinct()
	{
		// Arrange
		DataClassification[] classifications = [Taxonomy.PhoneNumber, Taxonomy.EmailAddress, Taxonomy.Identifier, Taxonomy.WebhookUrl];

		// Act
		int distinct = classifications.Distinct().Count();

		// Assert
		Assert.Equal(4, distinct);
	}

	/// <summary>
	/// Verifies that each property equals a classification built by hand with the same taxonomy and value names.
	/// </summary>
	[Fact]
	public void Classification_EqualsOneBuiltByHandWithTheSameNames()
	{
		// Assert
		Assert.Equal(new DataClassification("GoldBull", "PhoneNumber"), Taxonomy.PhoneNumber);
		Assert.Equal(new DataClassification("GoldBull", "EmailAddress"), Taxonomy.EmailAddress);
		Assert.Equal(new DataClassification("GoldBull", "Identifier"), Taxonomy.Identifier);
		Assert.Equal(new DataClassification("GoldBull", "WebhookUrl"), Taxonomy.WebhookUrl);
	}

	#endregion

	#region Attribute classifications

	/// <summary>
	/// Verifies that <see cref="PhoneNumberDataAttribute"/> carries the phone number classification.
	/// </summary>
	[Fact]
	public void PhoneNumberDataAttribute_CarriesThePhoneNumberClassification()
	{
		// Act
		PhoneNumberDataAttribute attribute = new();

		// Assert
		Assert.Equal(Taxonomy.PhoneNumber, attribute.Classification);
	}

	/// <summary>
	/// Verifies that <see cref="EmailAddressDataAttribute"/> carries the email address classification.
	/// </summary>
	[Fact]
	public void EmailAddressDataAttribute_CarriesTheEmailAddressClassification()
	{
		// Act
		EmailAddressDataAttribute attribute = new();

		// Assert
		Assert.Equal(Taxonomy.EmailAddress, attribute.Classification);
	}

	/// <summary>
	/// Verifies that <see cref="IdentifierDataAttribute"/> carries the identifier classification.
	/// </summary>
	[Fact]
	public void IdentifierDataAttribute_CarriesTheIdentifierClassification()
	{
		// Act
		IdentifierDataAttribute attribute = new();

		// Assert
		Assert.Equal(Taxonomy.Identifier, attribute.Classification);
	}

	/// <summary>
	/// Verifies that <see cref="WebhookUrlDataAttribute"/> carries the webhook URL classification.
	/// </summary>
	[Fact]
	public void WebhookUrlDataAttribute_CarriesTheWebhookUrlClassification()
	{
		// Act
		WebhookUrlDataAttribute attribute = new();

		// Assert
		Assert.Equal(Taxonomy.WebhookUrl, attribute.Classification);
	}

	#endregion

	#region Attribute usage

	/// <summary>
	/// Verifies that every attribute can be placed on parameters, properties and fields only, once per member, and is inherited.
	/// </summary>
	/// <param name="attributeType">The attribute type.</param>
	[Theory]
	[InlineData(typeof(PhoneNumberDataAttribute))] // Phone number
	[InlineData(typeof(EmailAddressDataAttribute))] // Email address
	[InlineData(typeof(IdentifierDataAttribute))] // Identifier
	[InlineData(typeof(WebhookUrlDataAttribute))] // Webhook URL
	public void AttributeUsage_OfEveryAttribute_IsParameterPropertyAndFieldSingleAndInherited(Type attributeType)
	{
		// Act
		AttributeUsageAttribute? usage = attributeType.GetCustomAttribute<AttributeUsageAttribute>();

		// Assert
		Assert.NotNull(usage);
		Assert.Equal(AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Field, usage.ValidOn);
		Assert.False(usage.AllowMultiple);
		Assert.True(usage.Inherited);
	}

	/// <summary>
	/// Verifies that every attribute is sealed and derives from <see cref="DataClassificationAttribute"/>.
	/// </summary>
	/// <param name="attributeType">The attribute type.</param>
	[Theory]
	[InlineData(typeof(PhoneNumberDataAttribute))] // Phone number
	[InlineData(typeof(EmailAddressDataAttribute))] // Email address
	[InlineData(typeof(IdentifierDataAttribute))] // Identifier
	[InlineData(typeof(WebhookUrlDataAttribute))] // Webhook URL
	public void Type_OfEveryAttribute_IsSealedAndDerivesFromDataClassificationAttribute(Type attributeType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(attributeType);

		// Assert
		Assert.True(attributeType.IsSealed);
		Assert.True(attributeType.IsSubclassOf(typeof(DataClassificationAttribute)));
	}

	/// <summary>
	/// Verifies that the attributes written on a property, a field and two parameters are retrievable by reflection with the
	/// classification of each.
	/// </summary>
	[Fact]
	public void GetCustomAttribute_OnClassifiedMembers_ReturnsEachClassification()
	{
		// Arrange
		PropertyInfo phone = typeof(ClassifiedSample).GetProperty(nameof(ClassifiedSample.Phone))!;
		FieldInfo email = typeof(ClassifiedSample).GetField(nameof(ClassifiedSample.Email))!;
		ParameterInfo[] parameters = typeof(ClassifiedSample).GetMethod(nameof(ClassifiedSample.Send))!.GetParameters();

		// Act
		DataClassificationAttribute? onProperty = phone.GetCustomAttribute<DataClassificationAttribute>();
		DataClassificationAttribute? onField = email.GetCustomAttribute<DataClassificationAttribute>();
		DataClassificationAttribute? onId = parameters[0].GetCustomAttribute<DataClassificationAttribute>();
		DataClassificationAttribute? onWebhook = parameters[1].GetCustomAttribute<DataClassificationAttribute>();

		// Assert
		Assert.Equal(Taxonomy.PhoneNumber, onProperty?.Classification);
		Assert.Equal(Taxonomy.EmailAddress, onField?.Classification);
		Assert.Equal(Taxonomy.Identifier, onId?.Classification);
		Assert.Equal(Taxonomy.WebhookUrl, onWebhook?.Classification);
	}

	#endregion
}
