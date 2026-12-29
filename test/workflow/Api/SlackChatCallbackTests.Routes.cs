// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Workflow.Api;

/// <summary>
/// What holds for the Slack route as a route: it is reached without a credential of this API, the workflow names of the
/// mapped user apply although the route is outside the name proof of the other routes, and nothing secret is logged.
/// </summary>
public sealed partial class SlackChatCallbackTests
{
	[Fact]
	public async Task AFallbackPolicyOfTheHost_AsksSlackForNothing()
	{
		using ChatTestHost host = new(services: static services => services.AddAuthorizationBuilder()
			.SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId)).ConfigureAwait(true);
		_ = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Single(host.Store.Resolutions);
	}

	[Theory]
	[InlineData("Orders*", 1)]
	[InlineData("Payroll*", 0)]
	[InlineData(null, 0)]
	public async Task TheWorkflowNamesOfTheUser_ApplyToAClick(string? allowed, int decided)
	{
		using ChatTestHost host = new(services: services => services.AddSingleton<IWorkflowNameAuthorizer>(
			allowed is null ? new FakeWorkflowNameAuthorizer() : new FakeWorkflowNameAuthorizer(allowed)));
		host.Store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, "inst-1", "exec-1") with { Name = "Orders" };
		string approvalId = host.Store.Open(ChatTestHost.OPERATIONS);

		using HttpResponseMessage response = await SendAsync(host, Click(approvalId)).ConfigureAwait(true);
		(_, JsonNode answer) = await AnswerAsync(host).ConfigureAwait(true);

		Assert.Equal(decided, host.Store.Resolutions.Count);
		Assert.Equal(decided == 1, (bool)answer["replace_original"]!);
	}

	/// <summary>Every log entry of the host, the framework's included, over the ways a click can go.</summary>
	/// <returns>A task.</returns>
	[Fact]
	public async Task NoSecretSignatureResponseAddressOrTypedText_IsLogged()
	{
		using EveryLog log = new();
		using ChatTestHost host = new(services: log.AddTo);
		List<string> secret = [ChatTestHost.SIGNING_SECRET, "answer-token", "a-private-reason", "Restart the core router"];

		async Task ClickAsync(string payload, string key = ChatTestHost.SIGNING_SECRET)
		{
			string body = Form(payload);
			long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			string signature = Sign(key, now, body);
			secret.Add(signature[3..]);
			using HttpResponseMessage response = await PostAsync(host, body, now, signature).ConfigureAwait(true);
		}

		await ClickAsync(Click(host.Store.Open(ChatTestHost.OPERATIONS), ApprovalDecision.Deny, "a-private-reason")).ConfigureAwait(true);
		await ClickAsync(Click(host.Store.Open(ChatTestHost.OPERATIONS)), "another-secret-of-enough-length").ConfigureAwait(true);
		host.Slack.Reply = static _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
		await ClickAsync(Click(host.Store.Open(ChatTestHost.OPERATIONS))).ConfigureAwait(true);
		// The message of a client's exception can hold the address it was sent to.
		host.Slack.Reply = static address => throw new HttpRequestException($"Nobody answered at {address}.");
		await ClickAsync(Click(host.Store.Open(ChatTestHost.OPERATIONS))).ConfigureAwait(true);
		host.Mapper.Principal = static () => null;
		await ClickAsync(Click(host.Store.Open(ChatTestHost.OPERATIONS), ApprovalDecision.Deny, "a-private-reason")).ConfigureAwait(true);

		// The entries of the chat code and of the framework are both there, so an empty capture cannot pass.
		Assert.Contains(log.Lines, static line => line.StartsWith("GoldBull.Workflow.Api.Chat.", StringComparison.Ordinal) && line.Contains("was not sent", StringComparison.Ordinal));
		Assert.Contains(log.Lines, static line => line.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal));
		Assert.All(secret, value => Assert.DoesNotContain(log.Lines, line => line.Contains(value, StringComparison.Ordinal)));
	}
}
