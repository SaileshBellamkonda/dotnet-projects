// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests the one call that registers the OpsRotaPlus steps and their options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RegistrationTests
{
	private static readonly Type[] Contracts =
	[
		typeof(IOpsRotaPlusCoreSteps),
		typeof(IOpsRotaPlusEmailNotificationSteps),
		typeof(IOpsRotaPlusSmsNotificationSteps),
		typeof(IOpsRotaPlusSmsStatusSteps),
		typeof(IOpsRotaPlusPhoneCallNotificationSteps),
		typeof(IOpsRotaPlusPushNotificationSteps),
		typeof(IOpsRotaPlusSlackNotificationSteps),
		typeof(IOpsRotaPlusTeamsNotificationSteps),
		typeof(IOpsRotaPlusWebhookNotificationSteps),
	];

	[Fact]
	public async Task AddOpsRotaPlusSteps_AWorkerPublishesEveryStepOfTheContracts()
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(30));
		ServiceCollection services = Services(static _ => { });
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");

		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			IWorkflowWorkerRegistry registry = (IWorkflowWorkerRegistry)provider.GetRequiredService<IWorkflowStore>();
			WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
			await worker.StartAsync(deadline.Token);

			// A worker registers from a task of its own once it has started.
			IReadOnlyList<WorkflowWorkerInfo>? workers;
			while ((workers = await registry.ListWorkersAsync(deadline.Token)) is not { Count: > 0 })
			{
				await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token);
			}

			await worker.StopAsync(forced: true, deadline.Token);

			IEnumerable<string> expected = Contracts
				.SelectMany(static contract => contract.GetMethods())
				.Select(static method => method.GetCustomAttribute<StepAttribute>()!.Name);
			Assert.Equal(expected.Order(StringComparer.Ordinal), workers[0].Steps.Select(static step => step.Name).Order(StringComparer.Ordinal));
		}
	}

	[Fact]
	public void AddOpsRotaPlusSteps_EveryContractResolves()
	{
		using ServiceProvider provider = Services(static _ => { }).BuildServiceProvider(validateScopes: true);

		foreach (Type contract in Contracts)
		{
			Assert.NotNull(provider.GetRequiredService(contract));
		}
	}

	// Adapters register under a key, so each channel has to find its service under the key of the options.
	[Fact]
	public async Task AddOpsRotaPlusSteps_StepsUseTheServiceKeyOfTheOptions()
	{
		SentSms sms = new();
		ServiceCollection services = Services(static options => options.SmsServiceKey = "text");
		services.AddKeyedSingleton<IOpsRotaPlusSmsNotificationService>("text", sms);
		services.AddSingleton<IOpsRotaPlusContactResolver>(new FixedResolver("+15550000000"));
		using ServiceProvider provider = services.BuildServiceProvider();

		await provider.GetRequiredService<IOpsRotaPlusSmsNotificationSteps>()
			.SendSmsAsync(Guid.CreateVersion7(), "text", TestContext.Current.CancellationToken);

		Assert.Equal("+15550000000", sms.Recipient);
	}

	// The webhook steps are the only ones that need connections, and a host that sends none need not register them.
	[Fact]
	public void AddOpsRotaPlusSteps_NoConnectionServices_Starts()
	{
		using ServiceProvider provider = Services(static _ => { }).BuildServiceProvider();

		provider.GetRequiredService<IStartupValidator>().Validate();

		Assert.Null(provider.GetService<IConnectionSource>());
		Assert.NotNull(provider.GetRequiredService<IOpsRotaPlusWebhookNotificationSteps>());
	}

	// Without the guard, a step of another library could send through a webhook connection.
	[Fact]
	public void AddOpsRotaPlusSteps_GuardsTheWebhookConnectionType()
	{
		using ServiceProvider provider = Services(static _ => { }).BuildServiceProvider();

		GuardedConnectionType guard = Assert.Single(provider.GetServices<GuardedConnectionType>());

		Assert.Equal("opsrotaplus-webhook", guard.Type);
		Assert.Equal(["OpsRotaPlus/"], guard.OwnerStepPrefixes);
	}

	public static TheoryData<string> WrongOptions => [.. Wrong.Keys];

	private static Dictionary<string, Action<OpsRotaPlusStepsOptions>> Wrong => new(StringComparer.Ordinal)
	{
		["MaxRepeats below zero"] = static options => options.MaxRepeats = -1,
		["MaxRepeats above the cap"] = static options => options.MaxRepeats = 11,
		["MaxReassignments below zero"] = static options => options.MaxReassignments = -1,
		["MaxRecipientsPerLevel zero"] = static options => options.MaxRecipientsPerLevel = 0,
		["SendTimeout zero"] = static options => options.SendTimeout = TimeSpan.Zero,
		["DeliveryCheckAfter zero"] = static options => options.DeliveryCheckAfter = TimeSpan.Zero,
		["MaxAlertDataBytes zero"] = static options => options.MaxAlertDataBytes = 0,
		["SlaWarnPercent zero"] = static options => options.SlaWarnPercent = 0,
		["SlaWarnPercent hundred"] = static options => options.SlaWarnPercent = 100,
		["SlaRecheckInterval zero"] = static options => options.SlaRecheckInterval = TimeSpan.Zero,
		["DeadlineSourceTimeout zero"] = static options => options.DeadlineSourceTimeout = TimeSpan.Zero,
		["SlaSourceStaleAfter zero"] = static options => options.SlaSourceStaleAfter = TimeSpan.Zero,
		["DefaultSeverity unknown"] = static options => options.DefaultSeverity = (AlertSeverity)99,
		["FallbackChannels unknown"] = static options => options.FallbackChannels.Add((NotificationType)99),
		["AllowedAutomationWorkflows blank"] = static options => options.AllowedAutomationWorkflows.Add(" "),
		["SlackChannels blank id"] = static options => options.SlackChannels["operations"] = " ",
	};

	[Theory]
	[MemberData(nameof(WrongOptions))]
	public void AddOpsRotaPlusSteps_WrongOption_FailsAtStart(string wrong)
	{
		ArgumentNullException.ThrowIfNull(wrong);

		using ServiceProvider provider = Services(Wrong[wrong]).BuildServiceProvider();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains(wrong.Split(' ')[0], Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(10)]
	public void AddOpsRotaPlusSteps_MaxRepeatsAtABound_Starts(int repeats)
	{
		using ServiceProvider provider = Services(options => options.MaxRepeats = repeats).BuildServiceProvider();

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	private static ServiceCollection Services(Action<OpsRotaPlusStepsOptions> configure)
	{
		ServiceCollection services = new();
		services.AddSingleton(SingleMethodProxy.Create<IOpsRotaPlusDataOperations>(string.Empty, static _ => null));
		services.AddSingleton(SingleMethodProxy.Create<IOpsRotaPlusAlertStore>(string.Empty, static _ => null));
		services.AddWorkflowWorker(builder => builder.AddOpsRotaPlusSteps(configure));
		return services;
	}

	private sealed class FixedResolver(string address) : IOpsRotaPlusContactResolver
	{
		public Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult<string?>(address);

		public Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult<string?>(address);
	}

	private sealed class SentSms : IOpsRotaPlusSmsNotificationService
	{
		public string? Recipient { get; private set; }

		public Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
		{
			Recipient = phoneNumber;
			return Task.FromResult<string?>("message-1");
		}
	}
}
