// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;

using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests the calls that register the escalation workflow and the alert service, and what stops a host at start: an
/// escalation needs a fallback group and channel unless the host allows none, and a way to send on each of those channels.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationRegistrationTests
{
	private static readonly Guid FallbackId = Guid.Parse("00000000-0000-0000-0000-0000000000c0");

	[Theory]
	[InlineData("no group", "FallbackGroupId")]
	[InlineData("empty group", "FallbackGroupId")]
	[InlineData("no channel", "FallbackChannels")]
	[InlineData("no service", "Sms")]
	[InlineData("service under another key", "Email")]
	[InlineData("no connections", "Webhook")]
	public void Escalation_IncompleteFallback_FailsAtStart(string missing, string named)
	{
		ServiceCollection services = Services(options =>
		{
			options.FallbackGroupId = missing switch { "no group" => null, "empty group" => Guid.Empty, _ => FallbackId };
			options.EmailServiceKey = missing == "service under another key" ? "mail" : null;

			if (missing != "no channel")
			{
				options.FallbackChannels.Add(missing switch
				{
					"no service" => NotificationType.Sms,
					"no connections" => NotificationType.Webhook,
					_ => NotificationType.Email,
				});
			}
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains(named, Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("complete")]
	[InlineData("complete with a key")]
	[InlineData("webhook with connections")]
	[InlineData("none allowed")]
	public void Escalation_CompleteFallbackOrNoneAllowed_Starts(string how)
	{
		ServiceCollection services = Services(options =>
		{
			if (how == "none allowed")
			{
				options.AllowNoFallbackGroup = true;
				return;
			}

			options.FallbackGroupId = FallbackId;
			options.EmailServiceKey = how == "complete with a key" ? "mail" : null;
			options.FallbackChannels.Add(how == "webhook with connections" ? NotificationType.Webhook : NotificationType.Email);
		});
		services.AddKeyedSingleton<IOpsRotaPlusEmailNotificationService>("mail", new FakeProviders());
		using WebhookConnectionTests.FakeConnections connections = new();
		services.AddSingleton<IConnectionSource>(connections);
		services.AddSingleton<IConnectionHttpClientProvider>(connections);
		using ServiceProvider provider = services.BuildServiceProvider();

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public async Task Escalation_ResolvesItsStepsAndTheAlertService()
	{
		ServiceCollection services = Services(static options => options.AllowNoFallbackGroup = true);
		services.AddWorkflowClient();
		services.AddOpsRotaPlusAlertService();
		ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);

		Assert.NotNull(provider.GetRequiredService<IOpsRotaPlusEscalationSteps>());
		Assert.NotNull(provider.GetRequiredService<IOpsRotaPlusAlertService>());
	}

	// An API host opens and acknowledges alerts and runs no worker, so it needs no channel and no fallback group.
	[Fact]
	public void AlertServiceAlone_StartsWithoutAFallbackGroup_AndTakesItsOwnOptions()
	{
		ServiceCollection services = Services(configure: null);
		services.AddWorkflowClient();
		services.AddOpsRotaPlusAlertService(static options => options.MaxRepeats = 11);
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("MaxRepeats", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Escalation_AWorkerPublishesEveryEscalationStep()
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(30));
		ServiceCollection services = Services(static options => options.AllowNoFallbackGroup = true);

		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			IWorkflowWorkerRegistry registry = (IWorkflowWorkerRegistry)provider.GetRequiredService<IWorkflowStore>();
			WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
			await worker.StartAsync(deadline.Token);
			IReadOnlyList<WorkflowWorkerInfo>? workers;

			while ((workers = await registry.ListWorkersAsync(deadline.Token)) is not { Count: > 0 })
			{
				await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token);
			}

			await worker.StopAsync(forced: true, deadline.Token);
			Assert.Equal(13, workers[0].Steps.Count);
		}
	}

	// Without configure the host has only the escalation workflow registration, or none at all.
	private static ServiceCollection Services(Action<OpsRotaPlusStepsOptions>? configure)
	{
		ServiceCollection services = new();
		services.AddSingleton(SingleMethodProxy.Create<IOpsRotaPlusDataOperations>(string.Empty, static _ => null));
		services.AddSingleton(SingleMethodProxy.Create<IOpsRotaPlusAlertStore>(string.Empty, static _ => null));
		services.AddSingleton(SingleMethodProxy.Create<IOpsRotaPlusSlaStore>(string.Empty, static _ => null));
		services.AddSingleton<IOpsRotaPlusEmailNotificationService>(new FakeProviders());
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");

		if (configure is not null)
		{
			services.Configure(configure);
			services.AddWorkflowWorker(static builder => builder.AddOpsRotaPlusEscalationWorkflow());
		}

		return services;
	}
}
