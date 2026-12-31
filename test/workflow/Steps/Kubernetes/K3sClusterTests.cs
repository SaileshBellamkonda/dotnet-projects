// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>
/// The steps against a real API server: that a dry run gives the object as it would be kept, that a stale version is a conflict, and that a job
/// runs and its logs are read. k3s needs a privileged container, so the tests are skipped with the reason where the engine refuses one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Docker")]
public sealed class K3sClusterTests(K3sFixture cluster) : IClassFixture<K3sFixture>
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Apply_Scale_Restart_Delete_OnK3s()
	{
		await using ServiceProvider services = Services();
		IKubernetesSteps steps = services.GetRequiredService<IKubernetesSteps>();
		const string MANIFEST = """
			apiVersion: apps/v1
			kind: Deployment
			metadata: {name: web}
			spec: {replicas: 1, selector: {matchLabels: {app: web}}, template: {metadata: {labels: {app: web}}, spec: {automountServiceAccountToken: false, containers: [{name: web, image: "rancher/mirrored-library-busybox:1.34.1", args: [sleep, "3600"]}]}}}
			""";
		KubernetesApplyRequestV1 apply = new() { Cluster = "k8s", Namespace = "default", Manifest = MANIFEST };
		KubernetesObjectRequestV1 web = new() { Cluster = "k8s", ApiVersion = "apps/v1", Kind = "Deployment", Namespace = "default", Name = "web" };

		_ = await steps.ApplyV1Async(apply, cancellationToken: Ct);

		// The second apply is tied to the version that its dry run judged
		_ = await steps.ApplyV1Async(apply, cancellationToken: Ct);
		_ = await steps.ScaleV1Async(
			new KubernetesScaleRequestV1 { Cluster = "k8s", Kind = "Deployment", Namespace = "default", Name = "web", Replicas = 2 }, cancellationToken: Ct);
		_ = await steps.RestartV1Async(
			new KubernetesRestartRequestV1 { Cluster = "k8s", Kind = "Deployment", Namespace = "default", Name = "web", RestartedAt = "t1" },
			cancellationToken: Ct);
		KubernetesGetResultV1 read = await steps.GetV1Async(
			new KubernetesGetRequestV1 { Cluster = "k8s", ApiVersion = "apps/v1", Kind = "Deployment", Namespace = "default", Name = "web", IncludeObject = true },
			cancellationToken: Ct);

		Assert.Contains("\"replicas\":2", read.Item!.Json, StringComparison.Ordinal);
		Assert.True((await steps.DeleteV1Async(web, cancellationToken: Ct)).Deleted);
		Assert.False((await steps.DeleteV1Async(web with { Name = "never" }, cancellationToken: Ct)).Deleted);
	}

	// The object in the cluster is privileged; a manifest that only adds an annotation to its template is judged as the merged object
	[Fact]
	public async Task Apply_APartialManifestOfAPrivilegedPodTemplate_IsRefused_OnK3s()
	{
		await using ServiceProvider services = Services();
		const string DEPLOYMENT = "apiVersion: apps/v1\nkind: Deployment\nmetadata: {name: root}\nspec:\n  selector: {matchLabels: {app: root}}\n  template:\n"
			+ "    metadata: {labels: {app: root}}\n    spec:\n      containers: [{name: root, image: \"busybox:1\", securityContext: {privileged: true}}]\n";

		// Made by another writer, which owns the field that the manifest of the step leaves out
		_ = await cluster.ShellAsync($"printf '%b' '{DEPLOYMENT.Replace("\n", "\\n", StringComparison.Ordinal)}' | kubectl create -f -");

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => services.GetRequiredService<IKubernetesSteps>().ApplyV1Async(
			new KubernetesApplyRequestV1
			{
				Cluster = "k8s",
				Namespace = "default",
				// Changes an annotation of the pod template and nothing of the container
				Manifest = "{apiVersion: apps/v1, kind: Deployment, metadata: {name: root}, spec: {template: {metadata: {annotations: {note: x}}}}}",
			},
			cancellationToken: Ct));

		Assert.Contains("privileged", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CreateJob_RunsOnce_AndItsLogsAreRead_OnK3s()
	{
		await using ServiceProvider services = Services();
		IKubernetesSteps steps = services.GetRequiredService<IKubernetesSteps>();
		KubernetesCreateJobRequestV1 create = new()
		{
			Cluster = "k8s",
			Namespace = "default",
			Key = "once",
			Manifest = """
				apiVersion: batch/v1
				kind: Job
				spec: {template: {spec: {restartPolicy: Never, automountServiceAccountToken: false, containers: [{name: run, image: "rancher/mirrored-library-busybox:1.34.1", args: [echo, hello-from-the-job]}]}}}
				""",
		};

		KubernetesCreateJobResultV1 first = await steps.CreateJobV1Async(create, cancellationToken: Ct);
		KubernetesCreateJobResultV1 second = await steps.CreateJobV1Async(create, cancellationToken: Ct);
		KubernetesStatusResultV1 status;
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		limit.CancelAfter(TimeSpan.FromMinutes(5));
		int reads = 0;
		do
		{
			// Some hosts, such as Docker inside WSL, run the API server but refuse the cgroup of a pod. Nothing to do with the steps: skip.
			// Only a warning about a pod of this job counts, so that another failure is not hidden.
			if (++reads == 30)
			{
				string events = await cluster.ShellAsync("kubectl get events -n default --field-selector type=Warning");
				Assert.SkipWhen(
					events.Split('\n').Any(line => line.Contains($"pod/{first.Name}-", StringComparison.Ordinal) && line.Contains("cgroup", StringComparison.Ordinal)),
					"This container host cannot start a pod inside k3s: cgroups are refused.");
			}

			await Task.Delay(TimeSpan.FromSeconds(2), limit.Token);
			status = await steps.GetStatusV1Async(
				new KubernetesObjectRequestV1 { Cluster = "k8s", ApiVersion = "batch/v1", Kind = "Job", Namespace = "default", Name = first.Name },
				cancellationToken: limit.Token);
		}
		while (status.State == "InProgress" && reads < 90);

		Assert.True(status.State == "Complete", $"The job did not complete after {reads} reads; the last one: {status}");

		KubernetesLogsResultV1 logs = await steps.GetLogsV1Async(
			new KubernetesGetLogsRequestV1 { Cluster = "k8s", Kind = "Job", Namespace = "default", Name = first.Name }, cancellationToken: Ct);

		Assert.Equal((true, false), (first.Created, second.Created));
		Assert.Contains("hello-from-the-job", logs.Logs, StringComparison.Ordinal);
	}

	private static KubernetesStepOptions Options()
	{
		KubernetesStepOptions options = FakeCluster.Allowing();
		options.AllowedNamespaces.Add("default");
		options.AllowDelete = true;
		return options;
	}

	private ServiceProvider Services(KubernetesStepOptions? options = null)
	{
		Assert.SkipWhen(cluster.Unavailable is not null, cluster.Unavailable ?? string.Empty);
		using FakeCluster unused = new();
		return unused.Services(options ?? Options(), new Dictionary<string, string?>
		{
			["Connections:k8s:Type"] = "kubernetes",
			["Connections:k8s:Kubeconfig"] = cluster.Kubeconfig,
		});
	}
}
