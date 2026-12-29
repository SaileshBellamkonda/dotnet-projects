// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A started or repeated delivery says where its run is, built as the start route builds it, and nothing else. Reading the
/// run is a normal call of the API with its policy and name patterns.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookLocationTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";
	private const string BODY = """{"action":"opened"}""";

	private static Dictionary<string, string?> GitHub() => new() { ["ci:Scheme"] = "GitHub" };

	[Fact]
	public async Task StartAndDuplicate_CarryTheLocationOfTheRun_UnderTheConfiguredPrefix()
	{
		using WebhookTestHost host = new(GitHub());
		using HttpResponseMessage started = await host.SendGitHubAsync("ci", BODY);
		string instanceId = host.Client.LastStart!.Value.InstanceId;
		string attempt2 = instanceId[..^1] + "2";
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot>
		{
			[instanceId] = RunFixtures.Snapshot(WorkflowStatus.Failed, instanceId),
			[attempt2] = RunFixtures.Snapshot(WorkflowStatus.Running, attempt2),
		};

		using HttpResponseMessage duplicate = await host.SendGitHubAsync("ci", BODY);

		Assert.Equal($"/v1/api/default/workflows/{instanceId}", started.Headers.Location!.OriginalString);
		Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
		Assert.Equal($"/v1/api/default/workflows/{attempt2}", duplicate.Headers.Location!.OriginalString);
		Assert.Empty(await started.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
		Assert.Empty(await duplicate.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task EventsAndRefusals_CarryNoLocation()
	{
		using WebhookTestHost host = new(new Dictionary<string, string?>
		{
			["pay:Scheme"] = "GitHub",
			["pay:Action"] = "RaiseEvent",
			["pay:EventName"] = "paid",
			["pay:InstanceIdExpression"] = "body.order",
		});
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot> { ["order-42"] = RunFixtures.Snapshot(WorkflowStatus.Running) };

		using HttpResponseMessage raised = await host.SendGitHubAsync("pay", """{"order":"order-42"}""");
		using HttpResponseMessage unknown = await host.SendGitHubAsync("pay", """{"order":"nothing"}""");
		using HttpResponseMessage unsigned = await host.SendAsync("pay", new StringContent(BODY, Encoding.UTF8, "application/json"));

		Assert.Equal(HttpStatusCode.Accepted, raised.StatusCode);
		Assert.Null(raised.Headers.Location);
		Assert.Null(unknown.Headers.Location);
		Assert.Null(unsigned.Headers.Location);
	}

	/// <summary>The address gives no access of its own: it needs a token, the read policy and a name pattern that covers the workflow.</summary>
	[Fact]
	public async Task TheLocation_IsReadOnlyWithTheAccessOfANormalRead()
	{
		SecurityKey key = JwtTestTokenFactory.CreateSigningKey();
		FakeWorkflowNameAuthorizer names = new("Order");
		using WebhookTestHost host = new(GitHub(), secured: true, services: services =>
		{
			services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
			{
				jwt.Authority = null;
				jwt.RequireHttpsMetadata = false;
				jwt.Configuration = new OpenIdConnectConfiguration();
				jwt.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(jwt.Configuration);
				jwt.TokenValidationParameters.ValidIssuer = ISSUER;
				jwt.TokenValidationParameters.ValidAudience = AUDIENCE;
				jwt.TokenValidationParameters.IssuerSigningKey = key;
			});
			services.AddSingleton<IWorkflowNameAuthorizer>(names);
		});
		using HttpResponseMessage started = await host.SendGitHubAsync("ci", BODY);
		string instanceId = host.Client.LastStart!.Value.InstanceId;
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot> { [instanceId] = RunFixtures.Snapshot(WorkflowStatus.Running, instanceId) };
		Uri location = started.Headers.Location!;
		string reader = JwtTestTokenFactory.CreateToken(key, ISSUER, AUDIENCE, [GoldBull.Workflow.Api.Security.WorkflowApiPolicies.WORKFLOWS_READ]);

		using HttpResponseMessage anonymous = await host.GetAsync(location);
		using HttpResponseMessage allowed = await host.GetAsync(location, reader);
		names.Patterns = ["Payment"];
		using HttpResponseMessage hidden = await host.GetAsync(location, reader);

		Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
		Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
	}

	/// <summary>Slack proves the address with a challenge, echoed only after the signature check.</summary>
	[Fact]
	public async Task SlackUrlVerification_EchoesTheChallengeOfAVerifiedSenderOnly()
	{
		using WebhookTestHost host = new(new Dictionary<string, string?> { ["chat:Scheme"] = "Slack" });
		const string CHALLENGE = """{"type":"url_verification","challenge":"3eZbrw1aBm2rZgRNFdxV2595E9CY3gmdALWMmHkvFXO7tYXAYM8P"}""";
		string time = "0";
		string signature = "v0=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookTestHost.SECRET), Encoding.UTF8.GetBytes($"v0:{time}:{CHALLENGE}")));

		using HttpResponseMessage refused = await host.SendAsync("chat", new StringContent(CHALLENGE, Encoding.UTF8, "application/json"));
		using HttpResponseMessage answered = await host.SendAsync(
			"chat",
			new StringContent(CHALLENGE, Encoding.UTF8, "application/json"),
			headers: [("X-Slack-Request-Timestamp", time), ("X-Slack-Signature", signature)]);

		Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
		Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
		Assert.Equal("text/plain", answered.Content.Headers.ContentType!.MediaType);
		Assert.Equal("3eZbrw1aBm2rZgRNFdxV2595E9CY3gmdALWMmHkvFXO7tYXAYM8P", await answered.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
		Assert.Equal(0, host.Starts);
	}
}
