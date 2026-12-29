// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.OpsRotaPlus.Alerts;
using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;

using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Tests the two calls a host makes for the intake and the links, and what stops it at start. Wrong settings would
/// otherwise only show when a delivery arrives, which is when somebody has to be paged.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class IntakeRegistrationTests
{
	private static ServiceProvider Build(Action<IWorkflowWorkerBuilder> configure)
	{
		ServiceCollection services = new();
		services.Configure<OpsRotaPlusStepsOptions>(options => options.AllowNoFallbackGroup = true);
		services.AddSingleton(SingleMethodProxy.Create<IOpsRotaPlusAcknowledgeTokenStore>("CreateAsync", _ => Task.CompletedTask));
		services.AddWorkflowWorker(configure);
		return services.BuildServiceProvider();
	}

	private static void Links(IWorkflowWorkerBuilder builder)
		=> builder.AddOpsRotaPlusAcknowledgeLinks(options => options.PublicBaseAddress = new Uri("https://oncall.example"));

	private static void Steps(IWorkflowWorkerBuilder builder)
		=> builder.AddOpsRotaPlusSteps(options => options.AllowNoFallbackGroup = true);

	private static AlertSourceOptions Source() => new() { DefaultAssignmentGroup = Guid.NewGuid() };

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheLinkComposer_ReplacesTheDefaultOne_InEitherOrder(bool linksFirst)
	{
		using ServiceProvider provider = Build(builder =>
		{
			if (linksFirst)
			{
				Links(builder);
				Steps(builder);
			}
			else
			{
				Steps(builder);
				Links(builder);
			}
		});

		Assert.IsType<AcknowledgeLinkComposer>(Assert.Single(provider.GetServices<IOpsRotaPlusMessageComposer>()));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("http://oncall.example")]
	[InlineData("/relative")]
	[InlineData("https://oncall.example/?team=a")]
	[InlineData("https://oncall.example/#top")]
	public void APublicAddressThatIsNotPlainHttps_StopsTheStart(string? address)
	{
		using ServiceProvider provider = Build(builder => builder.AddOpsRotaPlusAcknowledgeLinks(
			options => options.PublicBaseAddress = address is null ? null : new Uri(address, UriKind.RelativeOrAbsolute)));

		Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
	}

	[Theory]
	[InlineData(NotificationType.PhoneCall, 480)]
	[InlineData(NotificationType.Slack, 100)]
	[InlineData(NotificationType.Slack, 5000)]
	public void ALinkSettingThatCannotWork_StopsTheStart(NotificationType channel, int smsLength)
	{
		using ServiceProvider provider = Build(builder => builder.AddOpsRotaPlusAcknowledgeLinks(options =>
		{
			options.PublicBaseAddress = new Uri("https://oncall.example");
			options.AcknowledgeLinkChannels.Add(channel);
			options.MaxSmsBodyLength = smsLength;
		}));

		Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
	}

	[Theory]
	[InlineData("no source")]
	[InlineData("no group and no rule")]
	[InlineData("empty group")]
	[InlineData("rule without a group")]
	[InlineData("rule that is not JSON")]
	[InlineData("rule that matches everything")]
	[InlineData("unknown format")]
	[InlineData("unknown grouping")]
	[InlineData("generic without a key path")]
	[InlineData("empty severity label")]
	public void ASourceThatCannotWork_StopsTheStart(string mistake)
	{
		using ServiceProvider provider = Build(builder => builder.AddOpsRotaPlusAlertIntake(options =>
		{
			if (mistake == "no source")
			{
				return;
			}

			AlertSourceOptions source = Source();
			options.Sources["hook"] = source;

			switch (mistake)
			{
				case "no group and no rule":
					source.DefaultAssignmentGroup = null;
					break;
				case "empty group":
					source.DefaultAssignmentGroup = Guid.Empty;
					break;
				case "rule without a group":
					source.Rules.Add(new AlertRoutingRule { Condition = """{"==":[1,1]}""" });
					break;
				case "rule that is not JSON":
					source.Rules.Add(new AlertRoutingRule { Condition = "team = web", AssignmentGroupId = Guid.NewGuid() });
					break;
				case "rule that matches everything":
					source.Rules.Add(new AlertRoutingRule { Condition = "true", AssignmentGroupId = Guid.NewGuid() });
					break;
				case "unknown format":
					source.Format = (AlertFormat)99;
					break;
				case "unknown grouping":
					source.GroupBy = (AlertGrouping)99;
					break;
				case "generic without a key path":
					source.Format = AlertFormat.Generic;
					break;
				default:
					source.SeverityLabel = " ";
					break;
			}
		}));

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
		Assert.Contains(mistake == "no source" ? "Sources" : "hook", failure.Message, StringComparison.Ordinal);
	}

	// A delivery that cannot be applied opens an alert, which only an assignment group can hold; the fallback group is a group
	// of users. Without a place for that alert nobody is told, so the start fails unless a host may be without a fallback.
	[Theory]
	[InlineData(false, true, null)]
	[InlineData(false, false, null)]
	[InlineData(false, true, "00000000-0000-0000-0000-000000000000")]
	[InlineData(true, true, "00000000-0000-0000-0000-000000000000")]
	public void WithoutAPlaceForTheFailureAlert_TheStartFails(bool allowNoFallback, bool fallbackGroup, string? assignmentGroup)
	{
		using ServiceProvider provider = Build(builder => builder
			.AddOpsRotaPlusSteps(options =>
			{
				options.AllowNoFallbackGroup = allowNoFallback;
				options.FallbackGroupId = fallbackGroup ? Guid.NewGuid() : null;
			})
			.AddOpsRotaPlusAlertIntake(options =>
			{
				options.Sources["hook"] = Source();
				options.FailureAssignmentGroupId = assignmentGroup is null ? null : Guid.Parse(assignmentGroup, CultureInfo.InvariantCulture);
			}));

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
		Assert.Contains("FailureAssignmentGroupId", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AHostAllowedWithoutAFallback_NeedsNoPlaceForTheFailureAlert()
	{
		using ServiceProvider provider = Build(builder => builder
			.AddOpsRotaPlusSteps(options => options.AllowNoFallbackGroup = true)
			.AddOpsRotaPlusAlertIntake(options => options.Sources["hook"] = Source()));

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void ARuleOnlySource_Starts()
	{
		using ServiceProvider provider = Build(builder => builder.AddOpsRotaPlusAlertIntake(options =>
		{
			AlertSourceOptions source = new();
			source.Rules.Add(new AlertRoutingRule { Condition = """{"==":[{"var":"labels.team"},"web"]}""", AssignmentGroupId = Guid.NewGuid() });
			options.Sources["hook"] = source;
		}));

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	// The step names are recorded in history, so they are part of the contract.
	[Fact]
	public async Task TheIntake_AWorkerPublishesItsSteps()
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(30));
		ServiceCollection services = new();
		services.AddSingleton(SingleMethodProxy.Create<IOpsRotaPlusAlertStore>("GetAsync", _ => Task.FromResult<Alert?>(null)));
		services.AddSingleton(new SlaTable().Store);
		services.AddSingleton(new FakeAlertStore().Intake);
		services.AddSingleton(AlertServiceHost.Data(withPolicy: false));
		services.Configure<OpsRotaPlusStepsOptions>(options => options.AllowNoFallbackGroup = true);
		services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		services.AddWorkflowWorker(builder => builder.AddOpsRotaPlusAlertIntake(options => options.Sources["hook"] = Source()));
		services.AddWorkflowClient();

		ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);
		Assert.NotNull(provider.GetRequiredService<IOpsRotaPlusIntakeSteps>());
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

		Assert.Equal(
			["OpsRotaPlus/ApplyAlert", "OpsRotaPlus/ParseAlert", "OpsRotaPlus/ReportIntakeFailure"],
			workers[0].Steps.Select(step => step.Name).Order(StringComparer.Ordinal));
	}
}
