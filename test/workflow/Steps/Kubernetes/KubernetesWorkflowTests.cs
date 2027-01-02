// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow.Steps.Testing;
using GoldBull.Workflow.Testing;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>The two workflows, the marks of the library and the check of the options at the start.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KubernetesWorkflowTests
{
	private const string DEPLOYMENT = "apis/apps/v1/namespaces/apps/deployments/web";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("Complete")]
	[InlineData("Failed")]
	public async Task RunJob_WaitsForTheEnd_AndGivesTheLogsWhenAsked(string end)
	{
		using FakeCluster fake = new();
		int reads = 0;
		fake.Override = (method, target) =>
		{
			// The second read of the created job finds its condition
			if (method != "GET" || !target.Contains("/jobs/job-", StringComparison.Ordinal) || !fake.Objects.Keys.Any(static path => path.Contains("/jobs/", StringComparison.Ordinal)))
			{
				return null;
			}

			string condition = Interlocked.Increment(ref reads) > 1 ? "{\"type\":\"" + end + "\",\"status\":\"True\",\"reason\":\"Because\"}" : "";
			return LoopbackServer.Response("200 OK", "{\"metadata\":{\"uid\":\"u-1\"},\"status\":{\"conditions\":[" + condition + "]}}");
		};
		fake.Objects["api/v1/namespaces/apps/pods/p"] = """{"metadata":{"name":"p","ownerReferences":[{"uid":"u-1","controller":true}]}}""";

		WorkflowSnapshot state = await RunAsync(fake, "Kubernetes/RunJob", new KubernetesRunJobInput
		{
			Cluster = "k8s",
			Namespace = "apps",
			Manifest = "{apiVersion: batch/v1, kind: Job}",
			IncludeLogs = true,
		});

		Assert.True(state.Status == WorkflowStatus.Completed, state.FailureDetails?.ErrorMessage);
		KubernetesRunJobResult result = Output<KubernetesRunJobResult>(state);
		Assert.Equal((end, "done"), (result.State, result.Logs));
		Assert.Equal(end == "Failed" ? "Because" : null, result.Reason);
	}

	[Fact]
	public async Task WaitForRollout_ThatNeverEnds_FailsWithItsName()
	{
		using FakeCluster fake = new();
		fake.Objects[DEPLOYMENT] = """{"spec":{"replicas":2},"status":{}}""";

		WorkflowSnapshot state = await RunAsync(fake, "Kubernetes/WaitForRollout", new KubernetesWaitForRolloutInput
		{
			Cluster = "k8s",
			Namespace = "apps",
			Name = "web",
			Timeout = TimeSpan.FromMinutes(1),
		});

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Contains("apps/web", state.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheStepsOfTheLibrary_AreMarked()
	{
		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder =>
			{
				builder.Services.AddConnections(new ConfigurationBuilder().Build());
				_ = builder.AddKubernetesSteps().AddKubernetesWorkflows();
			},
			expectations: null,
			Ct);

		Assert.Empty(violations);
	}

	// A bare kind name fails at the start, not at the first run
	[Fact]
	public async Task Guard_ABareKindName_FailsTheStart()
	{
		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
				static builder =>
				{
					_ = builder.Services.AddConnections(new ConfigurationBuilder().Build());
					_ = builder.Services.Configure<KubernetesStepOptions>(static options => options.AllowedKinds.Add("Secret"));
					_ = builder.AddKubernetesSteps();
				},
				cancellationToken: Ct).ConfigureAwait(true);
			await environment.DisposeAsync().ConfigureAwait(true);
		});

		Assert.Contains("apps/Deployment", exception.Message, StringComparison.Ordinal);
	}

	private static TResult Output<TResult>(WorkflowSnapshot state) =>
		System.Text.Json.JsonSerializer.Deserialize<TResult>(state.Output!, System.Text.Json.JsonSerializerOptions.Web)!;

	private static async Task<WorkflowSnapshot> RunAsync(FakeCluster fake, string workflow, object input)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(fake.Settings).Build();
		KubernetesStepOptions allowed = FakeCluster.Allowing();
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			builder =>
			{
				_ = builder.Services.AddConnections(configuration);
				_ = builder.Services.Configure<KubernetesStepOptions>(options =>
				{
					foreach ((IList<string> into, IList<string> from) in new[]
					{
						(options.AllowedClusters, allowed.AllowedClusters), (options.AllowedNamespaces, allowed.AllowedNamespaces),
						(options.AllowedKinds, allowed.AllowedKinds), (options.AllowedVerbs, allowed.AllowedVerbs),
					})
					{
						foreach (string entry in from)
						{
							into.Add(entry);
						}
					}
				});
				_ = builder.AddKubernetesSteps().AddKubernetesWorkflows();
			},
			cancellationToken: Ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable disposal = environment.ConfigureAwait(true);
		WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync(workflow, "V1", input, Ct).ConfigureAwait(true);
		return await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
	}
}
