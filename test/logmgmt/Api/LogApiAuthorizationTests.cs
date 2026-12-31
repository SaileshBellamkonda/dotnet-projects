// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace GoldBull.LogMgmt.Api;

/// <summary>Who the log API lets in: it denies by default and does not start without an authorizer.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogApiAuthorizationTests
{
	private static readonly object s_search = new { from = LogApiHost.Start, to = LogApiHost.Start.AddDays(1) };

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Start_WithoutAnAuthorizer_FailsAsync()
	{
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			static () => LogApiHost.StartAsync(registerAuthorizer: false)).ConfigureAwait(true);

		Assert.Contains(nameof(ILogQueryAuthorizer), exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("logmgmt.raed", "scope")]
	[InlineData("logmgmt.read", " ")]
	public async Task Start_UnknownPolicyConfiguration_FailsAsync(string policy, string scope)
		=> await Assert.ThrowsAsync<InvalidOperationException>(
			() => LogApiHost.StartAsync(options => options.PolicyScopes[policy] = scope)).ConfigureAwait(true);

	[Fact]
	public async Task Start_WithoutAuthorizationOutsideDevelopment_FailsAsync()
		=> await Assert.ThrowsAsync<InvalidOperationException>(
			static () => LogApiHost.StartAsync(static options => options.DisableAuthorization = true)).ConfigureAwait(true);

	[Fact]
	public async Task Start_WithoutARange_FailsAsync()
		=> await Assert.ThrowsAsync<InvalidOperationException>(
			static () => LogApiHost.StartAsync(static options => options.MaximumRange = TimeSpan.Zero)).ConfigureAwait(true);

	[Fact]
	public async Task Search_AuthorizationDisabledInDevelopment_AcceptsAnAnonymousCallerAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(static options => options.DisableAuthorization = true, environment: "Development")
			.ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient client = host.Client(subject: null);

			using HttpResponseMessage response = await client.PostAsJsonAsync("logmgmt/v1/logs/search", s_search, Token).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
			Assert.Equal("anonymous", Assert.Single(host.Audits.Audits).Actor);
		}
	}

	[Fact]
	public async Task Search_CallerWithoutAnApplication_GetsAnEmptyResultAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("hidden", 1);
			using HttpClient client = host.Client();

			using HttpResponseMessage response = await client.PostAsJsonAsync("logmgmt/v1/logs/search", s_search, Token).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
			JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(Token).ConfigureAwait(true);
			Assert.Equal(0, body.GetProperty("entries").GetArrayLength());
			Assert.Equal(0, Assert.Single(host.Audits.Audits).RowCount);
		}
	}

	[Theory]
	[InlineData(null, "", HttpStatusCode.Unauthorized)]
	[InlineData("alice", "other", HttpStatusCode.Forbidden)]
	[InlineData("alice", "logmgmt.read.sensitive", HttpStatusCode.Forbidden)]
	[InlineData("alice", "other logmgmt.read", HttpStatusCode.OK)]
	public async Task Search_Caller_NeedsTheReadScopeAsync(string? subject, string scopes, HttpStatusCode expected)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient client = host.Client(subject, scopes);

			using HttpResponseMessage response = await client.PostAsJsonAsync("logmgmt/v1/logs/search", s_search, Token).ConfigureAwait(true);

			Assert.Equal(expected, response.StatusCode);
		}
	}

	[Fact]
	public async Task Search_PolicyWithAScopeOfItsOwn_NeedsThatScopeAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(static options => options.PolicyScopes[LogMgmtApiPolicyNames.READ] = "logs").ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient allowed = host.Client(scopes: "logs");
			using HttpClient refused = host.Client();

			using HttpResponseMessage first = await allowed.PostAsJsonAsync("logmgmt/v1/logs/search", s_search, Token).ConfigureAwait(true);
			using HttpResponseMessage second = await refused.PostAsJsonAsync("logmgmt/v1/logs/search", s_search, Token).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.OK, first.StatusCode);
			Assert.Equal(HttpStatusCode.Forbidden, second.StatusCode);
		}
	}
}
