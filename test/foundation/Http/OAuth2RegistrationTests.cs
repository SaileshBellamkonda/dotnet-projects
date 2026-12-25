// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http.Options;

using Microsoft.Extensions.Configuration;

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

	// Both sections would bind into the one options instance of the key, and the later one would overwrite the earlier.
	[Fact]
	public void AddOAuth2TokenHandler_WithASecondSectionUnderTheSameKey_Throws()
	{
		ServiceCollection services = new();
		_ = services.AddHttpClient("first").AddOAuth2TokenHandler("OAuth2:First", serviceKey: "tenant");
		IHttpClientBuilder second = services.AddHttpClient("second");

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => second.AddOAuth2TokenHandler("OAuth2:Second", serviceKey: "tenant"));

		Assert.Contains("OAuth2:First", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddOAuth2TokenHandler_WithTheSameSectionAndKeyTwice_Succeeds()
	{
		ServiceCollection services = new();
		_ = services.AddHttpClient("first").AddOAuth2TokenHandler("OAuth2:Shared", serviceKey: "tenant");

		IHttpClientBuilder second = services.AddHttpClient("second").AddOAuth2TokenHandler("OAuth2:Shared", serviceKey: "tenant");

		Assert.NotNull(second);
	}

	// A section named "a/b" without a key and a section "a" under the key "b" are two clients, although both read "a/b" when joined.
	[Fact]
	public async Task AddOAuth2TokenHandler_WithNamesThatReadAlikeWhenJoined_KeepsTheirTokensApart()
	{
		Dictionary<string, string?> settings = new(StringComparer.Ordinal);
		foreach (string section in (string[])["a/b", "a"])
		{
			settings[section + ":ClientId"] = "client";
			settings[section + ":ClientSecret"] = "secret";
			settings[section + ":TokenEndpoint"] = "https://auth.example/token";
		}

		using StubHttpMessageHandler endpoint = new(static _ => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
		{
			Content = new StringContent("""{"access_token":"t","token_type":"Bearer","expires_in":3600}"""),
		}));
		using StubHttpMessageHandler api = new(static _ => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)));
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		_ = services.AddHttpClient("joined").ConfigurePrimaryHttpMessageHandler(() => api).AddOAuth2TokenHandler("a/b");
		_ = services.AddHttpClient("keyed").ConfigurePrimaryHttpMessageHandler(() => api).AddOAuth2TokenHandler("a", serviceKey: "b");
		_ = services.AddHttpClient(OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => endpoint);
		await using ServiceProvider provider = services.BuildServiceProvider();
		IHttpClientFactory clients = provider.GetRequiredService<IHttpClientFactory>();

		foreach (string name in (string[])["joined", "keyed"])
		{
			using HttpClient client = clients.CreateClient(name);
			using HttpResponseMessage response = await client.GetAsync(new Uri("https://api.example/"), TestContext.Current.CancellationToken);
		}

		Assert.Equal(2, endpoint.Requests.Count);
	}
}
