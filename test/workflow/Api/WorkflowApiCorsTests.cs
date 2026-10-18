// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the opt-in CORS policy: a listed origin is let in to the control and admin planes and the approval routes, and
/// nobody is let in to the store plane.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApiCorsTests
{
	private const string LISTED_ORIGIN = "https://ops.example.test";
	private const string UNLISTED_ORIGIN = "https://elsewhere.example.test";
	private const string ALLOW_ORIGIN = "Access-Control-Allow-Origin";

	[Theory]
	[InlineData("GET", "/v1/api/default")]
	[InlineData("GET", "/v1/api/default/workflows")]
	[InlineData("GET", "/v1/api/default/workflows/instance/pending")]
	[InlineData("GET", "/v1/api/default/workflows/instance/pending/steps")]
	[InlineData("GET", "/v1/api/default/workflows/instance/events")]
	[InlineData("DELETE", "/v1/api/default/workflows/instance")]
	[InlineData("GET", "/v1/api/default/workflows/instance/rerun/preview")]
	[InlineData("POST", "/v1/api/default/workflows/instance/rerun")]
	[InlineData("POST", "/v1/api/default/admin/keys")]
	[InlineData("POST", "/v1/api/default/admin/maintenance")]
	[InlineData("GET", "/v1/api/hubs")]
	[InlineData("GET", "/v1/api/default/workers")]
	[InlineData("GET", "/v1/api/default/definitions")]
	[InlineData("POST", "/v1/api/default/entities/counter/call/a")]
	[InlineData("GET", "/v1/api/default/approvals")]
	[InlineData("POST", "/v1/api/default/approvals/approval/decision")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Preflight_FromAListedOrigin_IsAllowedAheadOfAuthentication(string method, string path)
	{
		// Secured, and a preflight carries no credential: answering it at all proves CORS runs before authentication.
		using WorkflowApiFactory factory = new(WithListedOrigin(WorkflowApiFactory.SecuredSettings()));
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await PreflightAsync(client, method, path, LISTED_ORIGIN).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(LISTED_ORIGIN, Header(response, ALLOW_ORIGIN));
		Assert.Contains("Authorization", Header(response, "Access-Control-Allow-Headers"), StringComparison.Ordinal);
		Assert.Contains("Content-Type", Header(response, "Access-Control-Allow-Headers"), StringComparison.Ordinal);
		Assert.Equal(method, Header(response, "Access-Control-Allow-Methods"));
		Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AResponse_ToAListedOrigin_ExposesTheHeadersAPageHasToRead()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WithListedOrigin(WorkflowApiFactory.UnsecuredSettings()));
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await SendFromAsync(client, HttpMethod.Get, "/v1/api/default/workflows?includeTotal=true", LISTED_ORIGIN).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(LISTED_ORIGIN, Header(response, ALLOW_ORIGIN));
		string exposed = Header(response, "Access-Control-Expose-Headers");
		Assert.Contains("X-Total-Count", exposed, StringComparison.Ordinal);
		Assert.Contains("Location", exposed, StringComparison.Ordinal);
		Assert.Contains("X-Next-Sequence", exposed, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefusedRequest_FromAListedOrigin_StillCarriesTheHeader_SoThePageCanReadTheRefusal()
	{
		using WorkflowApiFactory factory = new(WithListedOrigin(WorkflowApiFactory.SecuredSettings()));
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await SendFromAsync(client, HttpMethod.Get, "/v1/api/default/workflows", LISTED_ORIGIN).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Equal(LISTED_ORIGIN, Header(response, ALLOW_ORIGIN));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Preflight_FromAnUnlistedOrigin_IsNotAllowed()
	{
		using WorkflowApiFactory factory = new(WithListedOrigin(WorkflowApiFactory.SecuredSettings()));
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await PreflightAsync(client, "GET", "/v1/api/default/workflows", UNLISTED_ORIGIN).ConfigureAwait(true);

		Assert.False(response.Headers.Contains(ALLOW_ORIGIN));
	}

	[Theory]
	[InlineData("/v1/api/default/store/query")]
	[InlineData("/v1/api/default/store/send-messages")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheStorePlane_IsNeverOpenedToABrowser_EvenFromAListedOrigin(string path)
	{
		using WorkflowApiFactory factory = new(WithListedOrigin(WorkflowApiFactory.SecuredSettings()));
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage preflight = await PreflightAsync(client, "POST", path, LISTED_ORIGIN).ConfigureAwait(true);
		using HttpResponseMessage request = await SendFromAsync(client, HttpMethod.Post, path, LISTED_ORIGIN).ConfigureAwait(true);

		Assert.False(preflight.Headers.Contains(ALLOW_ORIGIN));

		// Unauthorized rather than anything else, so the absent header is not just a route that was never mapped.
		Assert.Equal(HttpStatusCode.Unauthorized, request.StatusCode);
		Assert.False(request.Headers.Contains(ALLOW_ORIGIN));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Preflight_WithNoOriginConfigured_IsNotAnswered()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await PreflightAsync(client, "GET", "/v1/api/default/workflows", LISTED_ORIGIN).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
		Assert.False(response.Headers.Contains(ALLOW_ORIGIN));
	}

	[Theory]
	[InlineData("*")]
	[InlineData(LISTED_ORIGIN, "*")]
	[InlineData("*", LISTED_ORIGIN)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWildcardOrigin_FailsToStart(params string[] origins)
	{
		ArgumentNullException.ThrowIfNull(origins);

		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		for (int index = 0; index < origins.Length; index++)
		{
			settings[$"WorkflowApi:Cors:AllowedOrigins:{index}"] = origins[index];
		}

		using WorkflowApiFactory factory = new(settings);

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		Assert.Contains("Cors:AllowedOrigins", failure.Message, StringComparison.Ordinal);
		Assert.Contains("'*'", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Adds the listed origin, and maps every opt-in plane so each can be probed.</summary>
	private static Dictionary<string, string?> WithListedOrigin(Dictionary<string, string?> settings)
	{
		settings["WorkflowApi:Cors:AllowedOrigins:0"] = LISTED_ORIGIN;
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:EnableAdmin"] = "true";
		settings["WorkflowApi:EnableApprovals"] = "true";
		return settings;
	}

	private static async Task<HttpResponseMessage> PreflightAsync(HttpClient client, string method, string path, string origin)
	{
		using HttpRequestMessage request = new(HttpMethod.Options, new Uri(path, UriKind.Relative));
		request.Headers.Add("Origin", origin);
		request.Headers.Add("Access-Control-Request-Method", method);
		request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
		return await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static async Task<HttpResponseMessage> SendFromAsync(HttpClient client, HttpMethod method, string path, string origin)
	{
		using HttpRequestMessage request = new(method, new Uri(path, UriKind.Relative));
		request.Headers.Add("Origin", origin);
		return await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static string Header(HttpResponseMessage response, string name)
		=> response.Headers.TryGetValues(name, out IEnumerable<string>? values) ? string.Join(',', values) : string.Empty;
}
