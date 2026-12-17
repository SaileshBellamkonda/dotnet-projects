// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;

using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

public sealed partial class LocalTestIdentityProviderTests
{
	// The example of RFC 7636 appendix B.
	private const string CODE_VERIFIER = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
	private const string CODE_CHALLENGE = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
	private const string REDIRECT_URI = "http://localhost/signin-oidc";

	[Theory]
	[InlineData("another-verifier-that-was-never-hashed-into-the-challenge")]
	[InlineData("")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Token_WhenTheCodeVerifierDoesNotMatchTheChallenge_IsRefused(string verifier)
	{
		// Without the check, a client that sends the wrong verifier, or none, signs in all the same and no test of a client can see it.
		LocalTestIdentityProvider identityProvider = new();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);
		string code = await AuthorizeAsync(client, $"&code_challenge={CODE_CHALLENGE}&code_challenge_method=S256").ConfigureAwait(true);

		HttpStatusCode status = await ExchangeAsync(client, code, verifier: verifier, redirectUri: REDIRECT_URI).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Token_WhenTheCodeVerifierMatchesTheChallenge_IssuesTokens()
	{
		LocalTestIdentityProvider identityProvider = new();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);
		string code = await AuthorizeAsync(client, $"&code_challenge={CODE_CHALLENGE}&code_challenge_method=S256").ConfigureAwait(true);

		HttpStatusCode status = await ExchangeAsync(client, code, verifier: CODE_VERIFIER, redirectUri: REDIRECT_URI).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Token_WhenTheRedirectUriIsNotTheOneOfTheAuthorizationRequest_IsRefused()
	{
		LocalTestIdentityProvider identityProvider = new();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);
		string code = await AuthorizeAsync(client, string.Empty).ConfigureAwait(true);

		HttpStatusCode status = await ExchangeAsync(client, code, verifier: null, redirectUri: "http://localhost/another-callback").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, status);
	}

	[Theory]
	[InlineData("&code_challenge=" + CODE_CHALLENGE + "&code_challenge_method=plain")]
	[InlineData("&code_challenge=" + CODE_CHALLENGE)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Authorize_WithAChallengeMethodOtherThanS256_IsRefused(string challengeParameters)
	{
		// Discovery advertises S256 only, so a client that asks for another method is told so instead of being signed in.
		LocalTestIdentityProvider identityProvider = new();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);

		Uri location = new(await AuthorizeAsync(client, challengeParameters, expectCode: false).ConfigureAwait(true));

		Assert.Contains("error=invalid_request", location.Query, StringComparison.Ordinal);
		Assert.DoesNotContain("code=", location.Query, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Authorize_WithoutAChallenge_WhenTheProviderRequiresAProofKey_IsRefused()
	{
		LocalTestIdentityProvider identityProvider = new() { RequireProofKey = true };
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);

		Uri location = new(await AuthorizeAsync(client, string.Empty, expectCode: false).ConfigureAwait(true));

		Assert.Contains("error=invalid_request", location.Query, StringComparison.Ordinal);
		Assert.DoesNotContain("code=", location.Query, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Authorize_WithAChallenge_WhenTheProviderRequiresAProofKey_IssuesACode()
	{
		LocalTestIdentityProvider identityProvider = new() { RequireProofKey = true };
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);

		string code = await AuthorizeAsync(client, $"&code_challenge={CODE_CHALLENGE}&code_challenge_method=S256").ConfigureAwait(true);

		Assert.NotEmpty(code);
	}
}
