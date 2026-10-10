// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Http;

/// <summary>
/// Tests the validation and the secret values of <see cref="OAuth2ClientOptions"/>, reached through the public registration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OAuth2ClientOptionsValidationTests
{
	[Theory]
	[InlineData("token")]
	[InlineData("/oauth/token")]
	[InlineData("auth.example/token")]
	public void ValidateOnStart_WithARelativeTokenEndpoint_Fails(string endpoint)
	{
		using ServiceProvider provider = CreateProvider(endpoint);

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("TokenEndpoint must be an absolute", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ValidateOnStart_WithAnAbsoluteTokenEndpoint_Succeeds()
	{
		using ServiceProvider provider = CreateProvider("https://auth.example/token");

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Theory]
	[InlineData("B64:c2VjcmV0", "secret")]
	[InlineData("b64:c2VjcmV0", "secret")]
	[InlineData("B64:not base64", "B64%3Anot+base64")]
	[InlineData("c2VjcmV0", "c2VjcmV0")]
	public async Task SendAsync_SendsTheSecretAndThePasswordWithoutTheirBase64Obfuscation(string configured, string sent)
	{
		using OAuth2Harness harness = new(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["GrantType"] = "Password",
			["Username"] = "user",
			["ClientSecret"] = configured,
			["Password"] = configured,
		});
		using HttpClient client = harness.CreateApiClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		string body = Assert.Single(harness.TokenEndpoint.Requests).Body!;
		Assert.Contains($"client_secret={sent}", body, StringComparison.Ordinal);
		Assert.Contains($"password={sent}", body, StringComparison.Ordinal);
	}

	private static ServiceProvider CreateProvider(string tokenEndpoint)
	{
		Dictionary<string, string?> configuration = new(StringComparer.Ordinal)
		{
			["OAuth2:ClientId"] = "client",
			["OAuth2:ClientSecret"] = "secret",
			["OAuth2:TokenEndpoint"] = tokenEndpoint,
		};
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuration).Build());
		_ = services.AddHttpClient("api").AddOAuth2TokenHandler("OAuth2", validateOptionsOnStart: true);
		return services.BuildServiceProvider();
	}
}
