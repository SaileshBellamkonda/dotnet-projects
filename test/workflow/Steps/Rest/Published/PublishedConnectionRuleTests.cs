// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Connections;
using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.Published;

// A published step uses a connection only when the connection names it and states both limits.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublishedConnectionRuleTests
{
	private const string ROOT = "Connections:crm:";

	public static TheoryData<string> Refusals => new(
		"no list", "built-in names only", "other operation", "guarded with no list", "no methods", "empty methods",
		"no prefixes", "blank prefix", "methods as one value", "other type", "no type", "unknown");

	// One message for every reason, so a test run does not tell a publisher which connections a host has.
	[Theory]
	[MemberData(nameof(Refusals))]
	public async Task ARefusedConnection_SendsNothing_AndEveryRefusalReadsTheSame(string refusal)
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		Dictionary<string, string?> settings = host.Connection("crm", PublishedHost.STEP);
		Action<IServiceCollection>? configure = null;
		string connection = "crm";
		switch (refusal)
		{
			case "no list":
				settings.Remove(ROOT + "AllowedSteps:0");
				break;
			case "built-in names only":
				settings[ROOT + "AllowedSteps:0"] = "Rest/*";
				break;
			case "other operation":
				settings[ROOT + "AllowedSteps:0"] = "RestPublished/crm/list";
				break;
			case "guarded with no list":
				// The owner prefix of a guarded type admits a step without a list, which a published step must not use.
				settings.Remove(ROOT + "AllowedSteps:0");
				configure = static services => services.AddSingleton(new GuardedConnectionType("http", ["RestPublished/"]));
				break;
			case "no methods":
				settings.Remove(ROOT + "Limits:AllowedMethods:0");
				break;
			case "empty methods":
				settings[ROOT + "Limits:AllowedMethods:0"] = string.Empty;
				break;
			case "no prefixes":
				settings.Remove(ROOT + "Limits:AllowedPathPrefixes:0");
				break;
			case "blank prefix":
				settings[ROOT + "Limits:AllowedPathPrefixes:0"] = "  ";
				break;
			case "methods as one value":
				settings.Remove(ROOT + "Limits:AllowedMethods:0");
				settings[ROOT + "Limits:AllowedMethods"] = "GET";
				break;
			case "other type":
				settings[ROOT + "Type"] = "slack";
				break;
			case "no type":
				settings.Remove(ROOT + "Type");
				break;
			default:
				connection = "nowhere";
				break;
		}

		ServiceProvider worker = await host.StartWorkerAsync(settings, configure: configure).ConfigureAwait(true);

		(WorkflowSnapshot state, _) = await host.CallAsync(worker, connection: connection).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.EndsWith("REST operation 'crm/get' failed: the connection cannot be used by this published step.", state.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(host.Server.Requests);
		Assert.Contains(host.Log, line => line.Contains("may not use the connection", StringComparison.Ordinal));
		Assert.DoesNotContain(host.Log, line => line.Contains(host.Server.Address, StringComparison.Ordinal));
	}

	// A grant names one step of one hub: the service key is part of the name, and neither another key nor a bare name matches.
	[Theory]
	[InlineData("orders/RestPublished/crm/get", true, false)]
	[InlineData("RestPublished/crm/get", false, false)]
	[InlineData("billing/RestPublished/crm/get", false, true)]
	public async Task AGrantOfOneHub_DoesNotAdmitTheSameOperationOfAnother(string grant, bool orders, bool billing)
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document(), hub: "orders").ConfigureAwait(true);
		await host.PublishAsync(PublishedHost.Document(), hub: "billing").ConfigureAwait(true);
		ServiceProvider provider = await host.StartAsync(host.Connection("crm", grant), services =>
		{
			foreach (string key in (string[])["orders", "billing"])
			{
				services.AddKeyedSingleton(key, host.Store(key));
				services.AddWorkflowWorker(
					builder => builder.AddRestPublishedConnectors(key).AddAnnotatedWorkflowsFrom(typeof(CallPublished)),
					key,
					PublishedHost.Fast);
				services.AddWorkflowClient(key);
			}
		}).ConfigureAwait(true);

		(WorkflowSnapshot first, _) = await host.CallAsync(provider, "orders/" + PublishedHost.STEP, serviceKey: "orders").ConfigureAwait(true);
		(WorkflowSnapshot second, _) = await host.CallAsync(provider, "billing/" + PublishedHost.STEP, serviceKey: "billing").ConfigureAwait(true);

		Assert.Equal(orders, first.Status == WorkflowStatus.Completed);
		Assert.Equal(billing, second.Status == WorkflowStatus.Completed);
		Assert.Equal((orders ? 1 : 0) + (billing ? 1 : 0), host.Server.Requests.Count);
	}

	// The step name is matched as written, so a grant does not cover another spelling of the operation.
	[Fact]
	public async Task APatternGrant_AdmitsTheStepsItMatches()
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		ServiceProvider worker = await host.StartWorkerAsync(host.Connection("crm", "RestPublished/crm/*")).ConfigureAwait(true);

		(WorkflowSnapshot state, _) = await host.CallAsync(worker).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Single(host.Server.Requests);
	}
}
