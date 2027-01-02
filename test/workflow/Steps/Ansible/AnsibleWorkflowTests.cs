// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow.Steps.Testing;
using GoldBull.Workflow.Testing;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>The workflow, the marks of the library and the check of the options at the start.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnsibleWorkflowTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public async Task RunJob_ThatSucceeds_GivesItsOutputOnlyWhenAsked(bool workflowTemplate, bool includeOutput)
	{
		using FakeController fake = new() { Output = "done" };

		(WorkflowSnapshot state, _) = await RunAsync(fake, new AnsibleRunJobInput
		{
			Connection = "awx",
			TemplateId = workflowTemplate ? 9 : 7,
			IsWorkflowTemplate = workflowTemplate,
			Limit = "web",
			IncludeOutput = includeOutput,
		});

		Assert.True(state.Status == WorkflowStatus.Completed, state.FailureDetails?.ErrorMessage);
		AnsibleRunJobResult result = System.Text.Json.JsonSerializer.Deserialize<AnsibleRunJobResult>(state.Output!, System.Text.Json.JsonSerializerOptions.Web)!;
		Assert.Equal((workflowTemplate ? 43 : 42, "successful", includeOutput ? "done" : null), (result.JobId, result.Status, result.Output));
		Assert.Equal(includeOutput, fake.Calls.Any(static call => call.Contains("stdout", StringComparison.Ordinal)));
	}

	[Theory]
	[InlineData("failed")]
	[InlineData("error")]
	[InlineData("canceled")]
	public async Task RunJob_ThatDoesNotSucceed_FailsWithItsId(string status)
	{
		using FakeController fake = new() { Status = status };

		(WorkflowSnapshot state, _) = await RunAsync(fake, new AnsibleRunJobInput { Connection = "awx", TemplateId = 7, Limit = "web" });

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Contains("42", state.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Contains(status, state.FailureDetails.ErrorMessage, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunJob_ThatNeverEnds_TimesOutAndNamesTheJob()
	{
		using FakeController fake = new() { Status = "running" };

		(WorkflowSnapshot state, _) = await RunAsync(
			fake, new AnsibleRunJobInput { Connection = "awx", TemplateId = 7, Limit = "web", Timeout = TimeSpan.FromMinutes(1) });

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Contains("job 42", state.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunJob_ARefusedReply_LaunchesOnce_AndAReplayLaunchesNothing()
	{
		using FakeController fake = new();
		fake.Override = static (method, _) => method == "POST" ? LoopbackServer.Response("503 Service Unavailable") : null;

		(WorkflowSnapshot lost, _) = await RunAsync(fake, new AnsibleRunJobInput { Connection = "awx", TemplateId = 7, Limit = "web" });
		_ = Assert.Single(fake.Calls, static call => call.StartsWith("POST", StringComparison.Ordinal));
		Assert.Equal(WorkflowStatus.Failed, lost.Status);

		fake.Override = null;
		(WorkflowSnapshot state, WorkflowHistory history) = await RunAsync(fake, new AnsibleRunJobInput { Connection = "awx", TemplateId = 7, Limit = "web" });
		Assert.Equal(WorkflowStatus.Completed, state.Status);
		int requests = fake.Server.Requests.Count;

		WorkflowReplayResult replay = new WorkflowReplayer(static builder => builder.AddAnsibleWorkflows()).Replay(history);

		replay.EnsureDeterministic();
		Assert.Equal(requests, fake.Server.Requests.Count);
	}

	[Fact]
	public async Task TheStepsOfTheLibrary_AreMarked()
	{
		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder =>
			{
				builder.Services.AddConnections(new ConfigurationBuilder().Build());
				_ = builder.AddAnsibleSteps().AddAnsibleWorkflows();
			},
			expectations: null,
			Ct);

		Assert.Empty(violations);
	}

	[Fact]
	public async Task Launch_ASecretThatIsNoReference_FailsTheStart()
	{
		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
				static builder =>
				{
					_ = builder.Services.AddConnections(new ConfigurationBuilder().Build());
					_ = builder.Services.Configure<AnsibleStepOptions>(static options =>
						options.SecretExtraVariables[7] = new Dictionary<string, string> { ["a"] = "plain" });
					_ = builder.AddAnsibleSteps();
				},
				cancellationToken: Ct).ConfigureAwait(true);
			await environment.DisposeAsync().ConfigureAwait(true);
		});

		Assert.Contains("secret:", exception.Message, StringComparison.Ordinal);
	}

	private static async Task<(WorkflowSnapshot State, WorkflowHistory History)> RunAsync(FakeController fake, AnsibleRunJobInput input)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(fake.Settings).Build();
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			builder =>
			{
				_ = builder.Services.AddConnections(configuration);
				_ = builder.Services.Configure<AnsibleStepOptions>(static options =>
				{
					options.AllowedJobTemplateIds.Add(7);
					options.AllowedWorkflowTemplateIds.Add(9);
					options.AllowedLimits.Add("web");
				});
				_ = builder.AddAnsibleSteps().AddAnsibleWorkflows();
			},
			cancellationToken: Ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable disposal = environment.ConfigureAwait(true);
		WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Ansible/RunJob", "V1", input, Ct).ConfigureAwait(true);
		WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
		return (state, await environment.ExportHistoryAsync(instance.InstanceId, Ct).ConfigureAwait(true));
	}
}
