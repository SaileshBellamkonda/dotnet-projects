// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Workflow.Api;

/// <summary>
/// What holds for the Teams route as a route: it is reached without a credential of this API, the workflow names of the
/// mapped user apply although the route is outside the name proof of the other routes, and nothing secret is logged.
/// </summary>
public sealed partial class TeamsChatCallbackTests
{
	[Fact]
	public async Task AFallbackPolicyOfTheHost_AsksTheConnectorForNothingOfThisApi()
	{
		using ChatTestHost host = TeamsHost(services: static services => services.AddAuthorizationBuilder()
			.SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		_ = await AnswerAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		Assert.Single(host.Store.Resolutions);
	}

	[Theory]
	[InlineData("Orders*", 1)]
	[InlineData("Payroll*", 0)]
	[InlineData(null, 0)]
	public async Task TheWorkflowNamesOfTheUser_ApplyToAnAction(string? allowed, int decided)
	{
		using ChatTestHost host = TeamsHost(services: services => services.AddSingleton<IWorkflowNameAuthorizer>(
			allowed is null ? new FakeWorkflowNameAuthorizer() : new FakeWorkflowNameAuthorizer(allowed)));
		host.Store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, "inst-1", "exec-1") with { Name = "Orders" };
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		JsonNode answer = await AnswerAsync(host, Invoke(approvalId)).ConfigureAwait(true);

		Assert.Equal(decided, host.Store.Resolutions.Count);
		Assert.Equal(decided == 1 ? CARD : MESSAGE, (string?)answer["type"]);
	}

	/// <summary>Every log entry of the host, the framework's and the token validation's included, over the ways a request can go.</summary>
	/// <returns>A task.</returns>
	[Fact]
	public async Task NoTokenSecretOrText_IsLogged()
	{
		using EveryLog log = new();
		using ChatTestHost host = TeamsHost(services: log.AddTo);
		host.Configuration["Connections:teams:Auth:ClientSecret"] = "a-bot-client-secret";
		List<string> secret = ["a-bot-client-secret", "a-private-reason", "A user"];

		async Task ActAsync(JsonObject activity, string token)
		{
			// The claims and the signature apart, as half a token in a log is a leak as well.
			secret.AddRange(token.Split('.').Skip(1).Where(static part => part.Length > 0));
			using HttpResponseMessage response = await PostAsync(host, activity.ToJsonString(), token).ConfigureAwait(true);
		}

		string good = host.Connector.Token();
		await ActAsync(Invoke(host.Store.Open(ChatTestHost.OPERATIONS), ApprovalDecision.Deny, "a-private-reason"), good).ConfigureAwait(true);
		await ActAsync(Invoke(host.Store.Open(ChatTestHost.OPERATIONS)), host.Connector.Token(audience: "another-bot")).ConfigureAwait(true);
		await ActAsync(Invoke(host.Store.Open(ChatTestHost.OPERATIONS)), host.Connector.Token(expiresIn: TimeSpan.FromMinutes(-6))).ConfigureAwait(true);
		await ActAsync(Invoke(host.Store.Open(ChatTestHost.OPERATIONS)), TeamsConnectorStandIn.TokenOfAnotherKey()).ConfigureAwait(true);
		await ActAsync(Invoke(host.Store.Open(ChatTestHost.OPERATIONS)), host.Connector.Token(serviceUrl: "https://attacker.example/")).ConfigureAwait(true);
		JsonObject foreign = Invoke(host.Store.Open(ChatTestHost.OPERATIONS), ApprovalDecision.Deny, "a-private-reason");
		foreign["channelData"]!["tenant"]!["id"] = "T999";
		await ActAsync(foreign, good).ConfigureAwait(true);
		host.Mapper.Principal = static () => throw new InvalidOperationException("The directory is down.");
		await ActAsync(Invoke(host.Store.Open(ChatTestHost.OPERATIONS), ApprovalDecision.Deny, "a-private-reason"), good).ConfigureAwait(true);
		await ActAsync(Other(host.Store.Open(ChatTestHost.OPERATIONS), "installationUpdate", null, "add"), good).ConfigureAwait(true);

		// The entries of the chat code and of the token validation are both there, so an empty capture cannot pass.
		Assert.Contains(log.Lines, static line => line.StartsWith("GoldBull.Workflow.Api.Chat.", StringComparison.Ordinal) && line.Contains("could not be worked on", StringComparison.Ordinal));
		Assert.Contains(log.Lines, static line => line.StartsWith("Microsoft.AspNetCore.Authentication.JwtBearer.", StringComparison.Ordinal));
		Assert.All(secret, value => Assert.DoesNotContain(log.Lines, line => line.Contains(value, StringComparison.Ordinal)));
	}
}
