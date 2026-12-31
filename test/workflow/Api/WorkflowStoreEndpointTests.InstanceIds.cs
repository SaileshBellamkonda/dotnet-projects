// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowStoreEndpointTests
{
	[Theory]
	[InlineData("a/b")]
	[InlineData("a.b")]
	[InlineData("a b")]
	[InlineData("a%2Fb")]
	[InlineData("@@k")]
	[InlineData("@a@")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_AnInstanceIdOutsideTheRule_Is400NamingTheField_AndCreatesNothing(string instanceId)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/create-workflow", UriKind.Relative),
			NewCreateRequest() with { InstanceId = instanceId },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("InstanceId", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Null(store.LastCreateWorkflowRequest);
	}

	[Theory]
	[InlineData("inst-1")]
	[InlineData("@counter@k")]
	[InlineData("order:2026_07-1@x")]
	[InlineData("Заказ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_AnInstanceIdInsideTheRule_ReachesTheStore(string instanceId)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/create-workflow", UriKind.Relative),
			NewCreateRequest() with { InstanceId = instanceId },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(instanceId, store.LastCreateWorkflowRequest!.InstanceId);
	}

	[Theory]
	[InlineData("send-messages", "a/b")]
	[InlineData("send-messages", "a.b")]
	[InlineData("send-messages", "@@k")]
	[InlineData("send-messages", "@a@")]
	[InlineData("send-messages", "")]
	[InlineData("send-messages/rerun", "a/b")]
	[InlineData("send-messages/rerun", "a b")]
	[InlineData("send-messages/rerun", "@a@")]
	[InlineData("send-messages/limits", "a/b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ABatchWithATargetOutsideTheRule_Is400NamingTheField_AndEnqueuesNothing(string route, string badTarget)
	{
		ArgumentNullException.ThrowIfNull(route);

		FakeWorkflowStore store = new() { CanReviveForRerun = true, SupportsStepLimits = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		bool rerun = route.EndsWith("rerun", StringComparison.Ordinal);

		// The first message is an ordinary one, which must not be queued either.
		WorkflowOutboundMessage[] messages =
		[
			new() { TargetInstanceId = "inst-1", Payload = "{}", RevivesForRerun = rerun },
			new() { TargetInstanceId = badTarget, Payload = "{}", RevivesForRerun = rerun },
		];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/store/{route}", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("TargetInstanceId", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Null(store.LastSentMessages);
	}

	[Theory]
	[InlineData("send-messages")]
	[InlineData("send-messages/rerun")]
	[InlineData("send-messages/limits")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ATargetOf256Characters_Is400_AndEnqueuesNothing(string route)
	{
		ArgumentNullException.ThrowIfNull(route);

		FakeWorkflowStore store = new() { CanReviveForRerun = true, SupportsStepLimits = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/store/{route}", UriKind.Relative),
			new WorkflowOutboundMessage[] { new() { TargetInstanceId = new string('a', 256), Payload = "{}", RevivesForRerun = true } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastSentMessages);
	}

	[Theory]
	[InlineData("send-messages", "inst-1")]
	[InlineData("send-messages", "@counter@k")]
	[InlineData("send-messages", "order:2026_07-1@x")]
	[InlineData("send-messages/rerun", "@counter@k")]
	[InlineData("send-messages/rerun", "Заказ")]
	[InlineData("send-messages/limits", "@counter@k")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ATargetInsideTheRule_ReachesTheStore(string route, string target)
	{
		ArgumentNullException.ThrowIfNull(route);

		FakeWorkflowStore store = new() { CanReviveForRerun = true, SupportsStepLimits = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/store/{route}", UriKind.Relative),
			new WorkflowOutboundMessage[] { new() { TargetInstanceId = target, Payload = "{}", RevivesForRerun = route.EndsWith("rerun", StringComparison.Ordinal) } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(target, Assert.Single(store.LastSentMessages!).TargetInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStoreRoute_RefusingAnId_NeverRepeatsItInTheProblem()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages", UriKind.Relative),
			new WorkflowOutboundMessage[] { new() { TargetInstanceId = "x/SECRETTOKEN", Payload = "{}" } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.DoesNotContain("SECRETTOKEN", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}
}
