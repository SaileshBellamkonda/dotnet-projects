// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// Tests <see cref="CoreHttpServiceCollectionExtensions.AddOAuth2TokenHandler"/>: one unkeyed registration per container.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OAuth2RegistrationTests
{
	[Fact]
	public void AddOAuth2TokenHandler_WithASecondUnkeyedSection_Throws()
	{
		ServiceCollection services = new();
		_ = services.AddHttpClient("first").AddOAuth2TokenHandler("OAuth2:First");

		IHttpClientBuilder second = services.AddHttpClient("second");

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => second.AddOAuth2TokenHandler("OAuth2:Second"));
		Assert.Contains("OAuth2:First", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddOAuth2TokenHandler_WithTheSameUnkeyedSectionTwice_Succeeds()
	{
		ServiceCollection services = new();
		_ = services.AddHttpClient("first").AddOAuth2TokenHandler("OAuth2:Shared");

		IHttpClientBuilder second = services.AddHttpClient("second").AddOAuth2TokenHandler("OAuth2:Shared");

		Assert.NotNull(second);
	}

	[Fact]
	public void AddOAuth2TokenHandler_WithAnotherSectionUnderItsOwnKey_Succeeds()
	{
		ServiceCollection services = new();
		_ = services.AddHttpClient("first").AddOAuth2TokenHandler("OAuth2:First");

		IHttpClientBuilder second = services.AddHttpClient("second").AddOAuth2TokenHandler("OAuth2:Second", serviceKey: "second");

		Assert.NotNull(second);
	}
}
