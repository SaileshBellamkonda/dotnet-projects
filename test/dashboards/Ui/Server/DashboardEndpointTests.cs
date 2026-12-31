// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;
using System.Text.Json;

namespace GoldBull.Dashboards.Ui.Server.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardEndpointTests
{
	private const string DEFINITION = """{"schemaVersion":1,"title":"Mine","widgets":[]}""";

	private const string ANY = "_dashboards/11111111-1111-1111-1111-111111111111";

	public static TheoryData<string, string> Calls => new()
	{
		{ "GET", "_dashboards" },
		{ "POST", "_dashboards" },
		{ "GET", ANY },
		{ "PUT", ANY + "?version=1" },
		{ "DELETE", ANY },
		{ "POST", ANY + "/copy" },
		{ "GET", ANY + "/shares" },
		{ "PUT", ANY + "/shares" },
		{ "PUT", ANY + "/preference" },
		{ "GET", ANY + "/revisions" },
		{ "GET", ANY + "/revisions/1" },
	};

	[Theory]
	[Trait("Case", "TC-SECURITY-001")]
	[Trait("Case", "TC-SECURITY-004")]
	[MemberData(nameof(Calls))]
	public async Task AnonymousCall_ShouldBeAnswered401WithoutARedirect(string method, string path)
	{
		await using DashboardTestHost host = await DashboardTestHost.StartAsync();

		using HttpResponseMessage response = await SendAsync(host.Client(user: null), method, path, "not json");

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Null(response.Headers.Location);
		Assert.Empty(await ReadAsync(response));
		Assert.True(response.Headers.CacheControl?.NoStore);
	}

	[Theory]
	[Trait("Case", "TC-SECURITY-002")]
	[MemberData(nameof(Calls))]
	public async Task CallWithoutTheHeaderOrFromAnotherSite_ShouldBeRefused(string method, string path)
	{
		await using DashboardTestHost host = await DashboardTestHost.StartAsync();
		using HttpClient foreign = host.Client("ada");
		foreign.DefaultRequestHeaders.Add("Sec-Fetch-Site", "cross-site");

		using HttpResponseMessage bare = await SendAsync(host.Client("ada", antiForgery: false), method, path, DEFINITION);
		using HttpResponseMessage cross = await SendAsync(foreign, method, path, DEFINITION);

		Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (bare.StatusCode, cross.StatusCode));
		Assert.Empty(await ReadAsync(bare));
		using HttpResponseMessage list = await SendAsync(host.Client("ada"), "GET", "_dashboards", body: null);
		Assert.Equal("[]", await ReadAsync(list));
	}

	[Fact]
	[Trait("Case", "TC-SECURITY-003")]
	public async Task Statuses_ShouldSurviveTheShellsErrorPages()
	{
		await using DashboardTestHost host = await DashboardTestHost.StartAsync();
		using HttpClient ada = host.Client("ada");
		string id = await CreateAsync(ada);

		using HttpResponseMessage missing = await SendAsync(ada, "GET", ANY, body: null);
		using HttpResponseMessage gone = await SendAsync(ada, "DELETE", ANY, body: null);
		using HttpResponseMessage stale = await SendAsync(ada, "PUT", $"_dashboards/{id}?version=99", DEFINITION);

		Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.Conflict), (missing.StatusCode, gone.StatusCode, stale.StatusCode));
		Assert.Empty(await ReadAsync(missing));
		Assert.All([missing, gone, stale], static response => Assert.True(response.Headers.CacheControl?.NoStore));
	}

	[Theory]
	[Trait("Case", "TC-SECURITY-009")]
	[InlineData("not json")]
	[InlineData("""{"schemaVersion":1,"title":"x","widgets":[null]}""")]
	public async Task UnreadableBody_ShouldBeRefused(string body)
	{
		await using DashboardTestHost host = await DashboardTestHost.StartAsync();

		using HttpResponseMessage response = await SendAsync(host.Client("ada"), "POST", "_dashboards", body);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("errors", await ReadAsync(response), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SECURITY-009")]
	public async Task OversizedBody_ShouldBeRefused()
	{
		await using DashboardTestHost host = await DashboardTestHost.StartAsync();

		using HttpResponseMessage response = await SendAsync(host.Client("ada"), "POST", "_dashboards", new string(' ', 600_000) + DEFINITION);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[Trait("Case", "TC-SECURITY-006")]
	public async Task AnotherUsersDashboard_ShouldNotBeFound()
	{
		await using DashboardTestHost host = await DashboardTestHost.StartAsync();
		string id = await CreateAsync(host.Client("ada"));
		using HttpClient eve = host.Client("eve");

		foreach ((string method, string suffix, string body) in new[]
		{
			("GET", "", ""), ("PUT", "?version=1", DEFINITION), ("DELETE", "", ""), ("POST", "/copy", """{"title":"x"}"""),
			("GET", "/shares", ""), ("PUT", "/shares", "[]"), ("PUT", "/preference", """{"isFavorite":true,"isDefault":false}"""),
			("GET", "/revisions", ""), ("GET", "/revisions/1", ""),
		})
		{
			using HttpResponseMessage response = await SendAsync(eve, method, $"_dashboards/{id}{suffix}", body);

			Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		}
	}

	private static async Task<string> CreateAsync(HttpClient client)
	{
		using HttpResponseMessage response = await SendAsync(client, "POST", "_dashboards", DEFINITION).ConfigureAwait(true);
		using JsonDocument created = JsonDocument.Parse(await ReadAsync(response).ConfigureAwait(true));

		return created.RootElement.GetProperty("summary").GetProperty("id").GetString()!;
	}

	private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path, string? body)
	{
		using HttpRequestMessage request = new(new HttpMethod(method), path);

		if (!string.IsNullOrEmpty(body))
		{
			request.Content = new StringContent(body, Encoding.UTF8, "application/json");
		}

		return await client.SendAsync(request, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	private static Task<string> ReadAsync(HttpResponseMessage response) => response.Content.ReadAsStringAsync(Xunit.TestContext.Current.CancellationToken);
}
