// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>Apply, Scale, Restart, Delete, jobs and logs.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KubernetesChangeTests
{
	private const string DEPLOYMENT = "apis/apps/v1/namespaces/apps/deployments/web";
	private const string CONFIGMAPS = "api/v1/namespaces/apps/configmaps/";

	private const string PRIVILEGED = """
		{"apiVersion":"apps/v1","kind":"Deployment","metadata":{"name":"web","namespace":"apps","resourceVersion":"1"},
		"spec":{"replicas":1,"template":{"spec":{"automountServiceAccountToken":false,"containers":[{"name":"web","image":"nginx:1","securityContext":{"privileged":true}}]}}}}
		""";

	private const string JOB = """
		apiVersion: batch/v1
		kind: Job
		metadata: {name: ignored}
		spec: {template: {spec: {restartPolicy: Never, automountServiceAccountToken: false, containers: [{name: run, image: "busybox:1", args: [echo, hi]}]}}}
		""";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Apply_AManifest_IsDryRunFirstAndThenSent()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		KubernetesApplyResultV1 result = await ApplyAsync(services, """
			apiVersion: v1
			kind: ConfigMap
			metadata: {name: a}
			data: {x: "1"}
			---
			apiVersion: v1
			kind: ConfigMap
			metadata: {name: b, namespace: apps}
			""");

		Assert.Equal(["a", "b"], result.Objects.Select(static item => item.Name));
		string[] patches = [.. fake.Calls.Where(static call => call.StartsWith("PATCH", StringComparison.Ordinal))];
		Assert.Equal(4, patches.Length);
		Assert.All(patches[..2], static call => Assert.Contains("fieldManager=goldbull-workflow&force=false&dryRun=All", call, StringComparison.Ordinal));
		Assert.All(patches[2..], static call => Assert.DoesNotContain("dryRun", call, StringComparison.Ordinal));
		Assert.Contains("Content-Type: application/apply-patch+yaml", fake.Server.Requests.Last(), StringComparison.Ordinal);
		Assert.Equal(2, fake.Objects.Count);
	}

	[Fact]
	public async Task Apply_ADryRun_ChangesNothing()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		KubernetesApplyResultV1 result = await Steps(services).ApplyV1Async(
			new KubernetesApplyRequestV1 { Cluster = "k8s", Namespace = "apps", Manifest = "{apiVersion: v1, kind: ConfigMap, metadata: {name: a}}", DryRun = true },
			cancellationToken: Ct);

		Assert.True(result.DryRun);
		Assert.Empty(fake.Objects);
	}

	// The manifest changes the image only; the object the server would keep is privileged
	[Fact]
	public async Task Apply_APartialManifestOfAPrivilegedWorkload_IsRefusedAfterTheDryRun()
	{
		using FakeCluster fake = new();
		fake.Objects[DEPLOYMENT] = PRIVILEGED;
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => ApplyAsync(services, """
			apiVersion: apps/v1
			kind: Deployment
			metadata: {name: web}
			spec: {template: {spec: {containers: [{name: web, image: "nginx:2"}]}}}
			"""));

		Assert.Contains("privileged", exception.Message, StringComparison.Ordinal);
		Assert.Equal(PRIVILEGED, fake.Objects[DEPLOYMENT]);
		Assert.All(fake.Calls.Where(static call => call.StartsWith("PATCH", StringComparison.Ordinal)),
			static call => Assert.Contains("dryRun=All", call, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("{apiVersion: example.com/v1, kind: Deployment, metadata: {name: web}}")]
	[InlineData("{apiVersion: v1, kind: List, items: []}")]
	[InlineData("{apiVersion: v1, kind: ConfigMap, metadata: {generateName: x}}")]
	[InlineData("{apiVersion: v1, kind: ConfigMap, metadata: {name: a, namespace: kube-system}}")]
	[InlineData("apiVersion: v1\nkind: ConfigMap\nmetadata: {name: a}\n---\napiVersion: v1\nkind: Service\nmetadata: {name: b}\n")]
	[InlineData("apiVersion: v1\nkind: ConfigMap\nmetadata: {name: a}\n---\napiVersion: v1\nkind: ConfigMap\nmetadata: {name: a}\n")]
	public async Task Apply_AManifestWithAnythingRefused_SendsNothing(string manifest)
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => ApplyAsync(services, manifest));

		Assert.Empty(fake.Server.Requests);
	}

	// The change between the dry run and the apply is a conflict, and another attempt judges again
	[Fact]
	public async Task Apply_AnObjectThatChangedAfterItWasJudged_IsAConflict()
	{
		using FakeCluster fake = new();
		fake.Objects[CONFIGMAPS + "a"] = """{"metadata":{"name":"a","namespace":"apps","resourceVersion":"7"}}""";
		string? applied = null;
		fake.Override = (method, target) =>
		{
			if (method == "PATCH" && !target.Contains("dryRun", StringComparison.Ordinal))
			{
				applied = fake.Server.Requests.Last();
				return LoopbackServer.Response("409 Conflict", """{"reason":"Conflict","message":"modified"}""");
			}

			return null;
		};
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => ApplyAsync(services, "{apiVersion: v1, kind: ConfigMap, metadata: {name: a}}"));

		Assert.Contains("\"resourceVersion\":\"7\"", applied, StringComparison.Ordinal);
		Assert.False(exception.FailureDetails?.IsNonRetriable ?? false);
		Assert.Contains("409", exception.Message, StringComparison.Ordinal);
	}

	// A controller writes the status in between, which is no reason to fail: the object is judged once more and the change sent
	[Fact]
	public async Task Apply_AConflictThatClears_IsJudgedAgain()
	{
		using FakeCluster fake = new();
		fake.Objects[CONFIGMAPS + "a"] = """{"metadata":{"name":"a","namespace":"apps","resourceVersion":"7"}}""";
		int changes = 0;
		fake.Override = (method, target) =>
			method == "PATCH" && !target.Contains("dryRun", StringComparison.Ordinal) && Interlocked.Increment(ref changes) == 1
				? LoopbackServer.Response("409 Conflict", """{"reason":"Conflict","message":"modified"}""")
				: null;
		await using ServiceProvider services = fake.Services();

		_ = await ApplyAsync(services, "{apiVersion: v1, kind: ConfigMap, metadata: {name: a}}");

		string[] patches = [.. fake.Calls.Where(static call => call.StartsWith("PATCH", StringComparison.Ordinal))];
		Assert.Equal(4, patches.Length);
		Assert.Contains("dryRun=All", patches[2], StringComparison.Ordinal);
	}

	[Fact]
	public async Task Scale_And_Restart_PatchTheWorkload()
	{
		using FakeCluster fake = new();
		fake.Objects[DEPLOYMENT] = """{"metadata":{"name":"web","resourceVersion":"1"},"spec":{"replicas":1,"template":{"spec":{"automountServiceAccountToken":false,"containers":[{"name":"web"}]}}}}""";
		await using ServiceProvider services = fake.Services();

		_ = await Steps(services).ScaleV1Async(
			new KubernetesScaleRequestV1 { Cluster = "k8s", Kind = "Deployment", Namespace = "apps", Name = "web", Replicas = 3 }, cancellationToken: Ct);
		KubernetesRestartResultV1 restarted = await Steps(services).RestartV1Async(
			new KubernetesRestartRequestV1 { Cluster = "k8s", Kind = "Deployment", Namespace = "apps", Name = "web", RestartedAt = "t1" }, cancellationToken: Ct);

		JsonNode stored = JsonNode.Parse(fake.Objects[DEPLOYMENT])!;
		Assert.Equal(3, (int)stored["spec"]!["replicas"]!);
		Assert.Equal("t1", (string?)stored["spec"]!["template"]!["metadata"]!["annotations"]!["kubectl.kubernetes.io/restartedAt"]);
		Assert.Equal("web", restarted.Reference.Name);
	}

	[Fact]
	public async Task Scale_APrivilegedWorkload_IsRefused()
	{
		using FakeCluster fake = new();
		fake.Objects[DEPLOYMENT] = PRIVILEGED;
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).ScaleV1Async(
			new KubernetesScaleRequestV1 { Cluster = "k8s", Kind = "Deployment", Namespace = "apps", Name = "web", Replicas = 9 }, cancellationToken: Ct));

		Assert.Contains("privileged", exception.Message, StringComparison.Ordinal);
		Assert.Equal(PRIVILEGED, fake.Objects[DEPLOYMENT]);
	}

	[Fact]
	public async Task Delete_AnObject_AlsoWhenItIsGone_Succeeds()
	{
		using FakeCluster fake = new();
		fake.Objects[CONFIGMAPS + "a"] = """{"metadata":{"name":"a"}}""";
		KubernetesStepOptions options = FakeCluster.Allowing();
		options.AllowDelete = true;
		await using ServiceProvider services = fake.Services(options);
		KubernetesObjectRequestV1 request = new() { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap", Namespace = "apps", Name = "a" };

		KubernetesDeleteResultV1 first = await Steps(services).DeleteV1Async(request, cancellationToken: Ct);
		KubernetesDeleteResultV1 second = await Steps(services).DeleteV1Async(request, cancellationToken: Ct);

		Assert.Equal((true, false), (first.Deleted, second.Deleted));
		Assert.Contains(fake.Calls, static call => call.EndsWith("configmaps/a?propagationPolicy=Background", StringComparison.Ordinal));
	}

	[Fact]
	public async Task CreateJob_TwiceWithOneKey_CreatesOnce_AndAnotherJobFails()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		KubernetesCreateJobResultV1 first = await CreateAsync(services, JOB);
		KubernetesCreateJobResultV1 second = await CreateAsync(services, JOB);
		StepFailureException other = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(services, JOB.Replace("busybox:1", "busybox:2", StringComparison.Ordinal)));

		Assert.Equal((true, false), (first.Created, second.Created));
		Assert.Equal(first.Name, second.Name);
		Assert.StartsWith("job-", first.Name, StringComparison.Ordinal);
		Assert.Contains("another job", other.Message, StringComparison.Ordinal);
		_ = Assert.Single(fake.Objects);
		Assert.Equal(2, fake.Calls.Count(static call => call.StartsWith("POST", StringComparison.Ordinal)));
	}

	[Theory]
	[InlineData("{apiVersion: v1, kind: ConfigMap, metadata: {name: a}}")]
	[InlineData("{apiVersion: batch/v1, kind: Job, metadata: {namespace: kube-system}}")]
	[InlineData("{apiVersion: batch/v1, kind: Job, spec: {template: {spec: {hostPID: true}}}}")]
	public async Task CreateJob_AnythingButAnAllowedJob_SendsNothing(string manifest)
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(services, manifest));

		Assert.Empty(fake.Server.Requests);
	}

	[Fact]
	public async Task GetLogs_OfAJob_ReadsItsLastPod_AndCapsTheText()
	{
		using FakeCluster fake = new() { PodLog = FakeCluster.TOKEN + " " + new string('a', 100) };
		fake.Objects["api/v1/namespaces/apps/pods/run-1"] = """{"metadata":{"name":"run-1","creationTimestamp":"2026-01-01T00:00:00Z","ownerReferences":[{"uid":"u-1","controller":true}]}}""";
		fake.Objects["api/v1/namespaces/apps/pods/run-2"] = """{"metadata":{"name":"run-2","creationTimestamp":"2026-01-02T00:00:00Z","ownerReferences":[{"uid":"u-1","controller":true}]}}""";
		KubernetesStepOptions options = FakeCluster.Allowing();
		options.MaxLogLength = 20;
		await using ServiceProvider services = fake.Services(options);
		fake.Objects["apis/batch/v1/namespaces/apps/jobs/run"] = """{"metadata":{"name":"run","uid":"u-1"}}""";
		KubernetesGetLogsRequestV1 request = new() { Cluster = "k8s", Kind = "Job", Namespace = "apps", Name = "run", TailLines = 5 };

		KubernetesLogsResultV1 logs = await Steps(services).GetLogsV1Async(request, cancellationToken: Ct);
		KubernetesLogsResultV1 omitted = await Steps(services).GetLogsV1Async(request with { OmitOutput = true }, cancellationToken: Ct);

		Assert.Equal(("[redacted] aaaaaaaaa", true), (logs.Logs, logs.Truncated));
		Assert.Null(omitted.Logs);
		Assert.Contains(fake.Calls, static call => call.Contains("pods/run-2/log?limitBytes=4116&tailLines=5", StringComparison.Ordinal));
	}

	private static IKubernetesSteps Steps(ServiceProvider services) => services.GetRequiredService<IKubernetesSteps>();

	private static Task<KubernetesApplyResultV1> ApplyAsync(ServiceProvider services, string manifest) => Steps(services).ApplyV1Async(
		new KubernetesApplyRequestV1 { Cluster = "k8s", Namespace = "apps", Manifest = manifest }, cancellationToken: Ct);

	private static Task<KubernetesCreateJobResultV1> CreateAsync(ServiceProvider services, string manifest) => Steps(services).CreateJobV1Async(
		new KubernetesCreateJobRequestV1 { Cluster = "k8s", Namespace = "apps", Manifest = manifest, Key = "nightly" }, cancellationToken: Ct);
}
