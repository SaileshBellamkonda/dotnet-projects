// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the service key of <c>AddNetTiller</c>: the key is the prefix of the names of the steps and activities of a credential domain, so a key with a slash is refused by both overloads with one fixed text, before anything is registered,
/// and every other key keeps working as it did.
/// </summary>
/// <remarks>
/// The expected texts below are written out in full on purpose: a test that read the constant of the code would pass whatever the text said.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AddNetTillerServiceKeyTests
{
	private const string REFUSED = "The service key of a credential domain must not contain '/', because the key is the prefix of the names of the steps and activities of the domain. (Parameter 'serviceKey')";

	private static bool HasKeyedClient(IServiceCollection services, string key) =>
		services.Any(descriptor => descriptor.ServiceType == typeof(INetTillerClient) && descriptor.IsKeyedService && Equals(descriptor.ServiceKey, key));

	private static bool HasUnkeyedClient(IServiceCollection services) =>
		services.Any(static descriptor => descriptor.ServiceType == typeof(INetTillerClient) && !descriptor.IsKeyedService);

	/// <summary>
	/// Verifies that a key with a slash at the start, in the middle or at the end is refused by the overload that takes options, with the fixed text and the name of the parameter, and that nothing was registered.
	/// </summary>
	/// <param name="key">The key.</param>
	[Theory]
	[InlineData("/lab")]
	[InlineData("lab/")]
	[InlineData("a/b")]
	[InlineData("a//b")]
	[InlineData("/")]
	[InlineData(" / ")]
	[InlineData("NetTiller/Lab")]
	public void AddNetTiller_WithAKeyThatHoldsASlash_ThrowsArgumentException_AndRegistersNothing(string key)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => services.AddNetTiller(configure: null, serviceKey: key));

		// Assert
		Assert.Equal("serviceKey", exception.ParamName);
		Assert.Equal(REFUSED, exception.Message);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that the overload that binds a configuration section refuses the same keys with the same text, and registers nothing either.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="validateOptionsOnStart">The start-up validation flag, which changes nothing about the refusal.</param>
	[Theory]
	[InlineData("/lab", false)]
	[InlineData("lab/", false)]
	[InlineData("a/b", true)]
	[InlineData("/", true)]
	public void AddNetTiller_WithASectionAndAKeyThatHoldsASlash_ThrowsArgumentException_AndRegistersNothing(string key, bool validateOptionsOnStart)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => services.AddNetTiller("NetTiller", key, validateOptionsOnStart));

		// Assert
		Assert.Equal("serviceKey", exception.ParamName);
		Assert.Equal(REFUSED, exception.Message);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that only the slash is refused: a key that is a reserved word, or holds a colon, a backslash, a dot, a dash or an underscore, is a key as before, for both overloads.
	/// </summary>
	/// <param name="key">The key.</param>
	[Theory]
	[InlineData("lab")]
	[InlineData("NetTiller")]
	[InlineData("lab:a")]
	[InlineData("lab\\a")]
	[InlineData("lab.1")]
	[InlineData("lab-1")]
	[InlineData("lab_1")]
	[InlineData("a b")]
	public void AddNetTiller_WithAKeyWithoutASlash_RegistersAKeyedClient(string key)
	{
		// Arrange
		ServiceCollection withOptions = new();
		ServiceCollection withSection = new();

		// Act
		INetTillerBuilder first = withOptions.AddNetTiller(configure: null, serviceKey: key);
		INetTillerBuilder second = withSection.AddNetTiller("NetTiller", key);

		// Assert
		Assert.Equal(key, first.Name);
		Assert.Equal(key, second.Name);
		Assert.True(HasKeyedClient(withOptions, key));
		Assert.True(HasKeyedClient(withSection, key));
		Assert.False(HasUnkeyedClient(withOptions));
		Assert.False(HasUnkeyedClient(withSection));
	}

	/// <summary>
	/// Verifies that a missing or blank key is still the default domain for both overloads, whatever the blank text is, so the refusal of a slash does not reach a key that is not one.
	/// </summary>
	/// <param name="key">The missing or blank key.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void AddNetTiller_WithAMissingOrBlankKey_IsTheDefaultRegistration(string? key)
	{
		// Arrange
		ServiceCollection withOptions = new();
		ServiceCollection withSection = new();

		// Act
		INetTillerBuilder first = withOptions.AddNetTiller(configure: null, serviceKey: key);
		INetTillerBuilder second = withSection.AddNetTiller("NetTiller", key);

		// Assert
		Assert.Null(first.Name);
		Assert.Null(second.Name);
		Assert.True(HasUnkeyedClient(withOptions));
		Assert.True(HasUnkeyedClient(withSection));
	}

	/// <summary>
	/// Verifies the order of the argument checks: a missing collection and a blank section name are refused as they were before, and are named in preference to a key with a slash.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithABadArgumentAndAKeyThatHoldsASlash_RefusesTheEarlierArgumentFirst()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentNullException nullCollection = Assert.Throws<ArgumentNullException>(() => CoreNetTillerServiceCollectionExtensions.AddNetTiller(null!, configure: null, serviceKey: "a/b"));
		ArgumentNullException nullCollectionWithSection = Assert.Throws<ArgumentNullException>(() => CoreNetTillerServiceCollectionExtensions.AddNetTiller(null!, "NetTiller", "a/b"));
		ArgumentException blankSection = Assert.Throws<ArgumentException>(() => services.AddNetTiller(" ", "a/b"));

		// Assert
		Assert.Equal("services", nullCollection.ParamName);
		Assert.Equal("services", nullCollectionWithSection.ParamName);
		Assert.Equal("configurationSectionName", blankSection.ParamName);
		Assert.Empty(services);
	}
}
