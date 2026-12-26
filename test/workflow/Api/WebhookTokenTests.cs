// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Api.Webhooks;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The token schemes: accepted only on a hook that names them, only with a token of at least 32 characters, and over HTTPS
/// unless the hook allows plain HTTP. A token proves who sends and nothing about the body, so these rules are all it has.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookTokenTests
{
	private const string TOKEN = "0123456789abcdef0123456789abcdef";
	private const string PREVIOUS = "fedcba9876543210fedcba9876543210";
	private const string SHORT = "0123456789abcdef0123456789abcde";

	/// <summary>The token schemes.</summary>
	public static TheoryData<string> Schemes => ["Bearer", "Basic"];

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Token_OverHttps_IsVerified(string scheme)
	{
		Assert.True(Verify(scheme, Authorization(scheme, TOKEN)).IsVerified);
		Assert.True(Verify(scheme, Authorization(scheme, PREVIOUS)).IsVerified);
	}

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Token_ThatIsWrong_IsRefused(string scheme)
	{
		Assert.False(Verify(scheme, Authorization(scheme, TOKEN[..^1] + "0")).IsVerified);
		Assert.False(Verify(scheme, Authorization(scheme, TOKEN + "0")).IsVerified);
		Assert.False(Verify(scheme, Authorization(scheme, string.Empty)).IsVerified);
		Assert.False(Verify(scheme, null).IsVerified);
		Assert.False(Verify(scheme, "Digest " + TOKEN).IsVerified);
		Assert.False(Verify(scheme, TOKEN).IsVerified);
	}

	/// <summary>A token below 32 characters can be guessed, so it is not accepted even when the sender knows it.</summary>
	/// <param name="scheme">The scheme.</param>
	[Theory]
	[MemberData(nameof(Schemes))]
	public void Token_ShorterThan32Characters_IsRefused(string scheme)
		=> Assert.False(Verify(scheme, Authorization(scheme, SHORT), secrets: [SHORT]).IsVerified);

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Token_SentTwice_IsRefused(string scheme)
	{
		HeaderDictionary headers = new() { ["Authorization"] = Authorization(scheme, TOKEN) };
		headers.Append("Authorization", Authorization(scheme, TOKEN));

		Assert.False(VerifyHeaders(scheme, headers).IsVerified);
	}

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Token_OverPlainHttp_IsRefusedUnlessTheHookAllowsIt(string scheme)
	{
		Assert.False(Verify(scheme, Authorization(scheme, TOKEN), url: "http://hooks.example.test/x").IsVerified);
		Assert.True(Verify(scheme, Authorization(scheme, TOKEN), url: "http://hooks.example.test/x", allowInsecure: true).IsVerified);
	}

	/// <summary>Before anything is read, the headers have to be of the kind of the scheme and sent over a transport the hook allows.</summary>
	/// <param name="scheme">The scheme.</param>
	[Theory]
	[MemberData(nameof(Schemes))]
	public void Headers_OfAnotherKindOrTransport_AreRefused(string scheme)
	{
		Assert.True(Check(scheme, Authorization(scheme, TOKEN)));
		Assert.False(Check(scheme, null));
		Assert.False(Check(scheme, "Digest " + TOKEN));
		Assert.False(Check(scheme, Authorization(scheme, TOKEN), url: "http://hooks.example.test/x"));

		static bool Check(string scheme, string? authorization, string url = "https://hooks.example.test/x")
		{
			WebhookHook hook = Hook(scheme);
			HeaderDictionary headers = [];
			if (authorization is not null)
			{
				headers["Authorization"] = authorization;
			}

			return hook.CheckHeaders(new WorkflowWebhookRequest
			{
				Headers = headers,
				Url = new Uri(url),
				Secrets = [],
				ReceivedAt = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
				Hook = hook.Options,
			});
		}
	}

	[Fact]
	public void Basic_WithAnotherUserName_IsRefused()
		=> Assert.False(Verify("Basic", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("other:" + TOKEN))).IsVerified);

	/// <summary>A password may hold a colon; the user name ends at the first one.</summary>
	[Fact]
	public void Basic_WithAColonInTheToken_IsVerified()
	{
		const string WITH_COLON = "0123456789abcdef:0123456789abcdef";

		Assert.True(Verify("Basic", Authorization("Basic", WITH_COLON), secrets: [WITH_COLON]).IsVerified);
	}

	[Fact]
	public void Basic_ThatIsNoBase64_IsRefused() => Assert.False(Verify("Basic", "Basic !!!").IsVerified);

	[Theory]
	[MemberData(nameof(Schemes))]
	public void TokenSchemes_DeclareAuthorizationSecretAndReadNoBody(string scheme)
	{
		WebhookHook hook = Hook(scheme);

		Assert.True(hook.Scheme.VerifiesHeadersOnly);
		Assert.Contains("Authorization", hook.Scheme.SecretHeaders);
	}

	/// <summary>A hook with a signed scheme accepts no token, whatever the token is.</summary>
	/// <param name="scheme">The signed scheme.</param>
	[Theory]
	[InlineData("GitHub")]
	[InlineData("Slack")]
	[InlineData("Stripe")]
	[InlineData("StandardWebhooks")]
	public void Token_OnASignedHook_IsRefused(string scheme)
	{
		Assert.False(Verify(scheme, Authorization("Bearer", TOKEN)).IsVerified);
		Assert.False(Verify(scheme, Authorization("Basic", TOKEN)).IsVerified);
	}

	private static string Authorization(string scheme, string token)
		=> scheme == "Bearer" ? "Bearer " + token : "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("alertmanager:" + token));

	private static WebhookHook Hook(string scheme, bool allowInsecure = false)
	{
		WorkflowApiOptions options = new()
		{
			Webhooks = new Dictionary<string, WorkflowWebhookOptions>
			{
				["alerts"] = new() { Scheme = scheme, Secret = "secret:env:A", UserName = "alertmanager", AllowInsecureTransport = allowInsecure },
			},
		};
		Assert.True(new WebhookHooks(options, [], new NoSecrets()).TryGet("alerts", out WebhookHook? hook));
		return hook;
	}

	private static WorkflowWebhookVerification Verify(
		string scheme,
		string? authorization,
		string url = "https://hooks.example.test/x",
		bool allowInsecure = false,
		string[]? secrets = null)
	{
		HeaderDictionary headers = [];
		if (authorization is not null)
		{
			headers["Authorization"] = authorization;
		}

		return VerifyHeaders(scheme, headers, url, allowInsecure, secrets);
	}

	private static WorkflowWebhookVerification VerifyHeaders(
		string scheme,
		HeaderDictionary headers,
		string url = "https://hooks.example.test/x",
		bool allowInsecure = false,
		string[]? secrets = null)
	{
		WebhookHook hook = Hook(scheme, allowInsecure);
		return hook.Verify(new WorkflowWebhookRequest
		{
			Headers = headers,
			Url = new Uri(url),
			Secrets = secrets ?? [TOKEN, PREVIOUS],
			ReceivedAt = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
			Hook = hook.Options,
		});
	}

	private sealed class NoSecrets : IConnectionSecrets
	{
		public ValueTask<string?> ReadAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

		public ValueTask<IReadOnlyList<string>> ReadRotatingAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
			=> ValueTask.FromResult<IReadOnlyList<string>>([]);
	}
}
