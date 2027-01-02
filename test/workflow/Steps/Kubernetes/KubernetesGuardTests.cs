// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Kubernetes.Internal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What the options refuse, and that a refusal comes before any request.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KubernetesGuardTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// Each row is one thing that is not allowed: the cluster, the namespace, the kind, a kind of the same name in another group, a list kind
	[Theory]
	[InlineData("other", "v1", "ConfigMap", "apps", "AllowedClusters")]
	[InlineData("k8s", "v1", "ConfigMap", "kube-system", "namespace")]
	[InlineData("k8s", "v1", "Service", "apps", "AllowedKinds")]
	[InlineData("k8s", "example.com/v1", "Deployment", "apps", "AllowedKinds")]
	[InlineData("k8s", "v1", "ConfigMapList", "apps", "list")]
	[InlineData("k8s", "v1", "List", "apps", "list")]
	[InlineData("k8s", "rbac.authorization.k8s.io/v1", "ClusterRole", null, "AllowedKinds")]
	[InlineData("k8s", "v1", "Namespace", null, "AllowedKinds")]
	[InlineData("k8s", "core/v1", "ConfigMap", "apps", "cannot be used")]
	[InlineData("k8s", "v1/../..", "ConfigMap", "apps", "cannot be used")]
	public async Task Guard_ATargetThatIsNotAllowed_IsRefusedBeforeAnyRequest(string cluster, string apiVersion, string kind, string? space, string expected)
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetV1Async(
			new KubernetesGetRequestV1 { Cluster = cluster, ApiVersion = apiVersion, Kind = kind, Namespace = space, Name = "x" }, cancellationToken: Ct));

		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
		Assert.True(exception.FailureDetails?.IsNonRetriable);
		Assert.Empty(fake.Server.Requests);
	}

	[Theory]
	[InlineData("..")]
	[InlineData("a/b")]
	[InlineData("a?dryRun=None")]
	[InlineData("a%2Fb")]
	public async Task Guard_ANameThatWouldChangeThePath_IsRefused(string name)
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetV1Async(
			new KubernetesGetRequestV1 { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap", Namespace = "apps", Name = name }, cancellationToken: Ct));

		Assert.Empty(fake.Server.Requests);
	}

	// Empty lists refuse everything they govern
	[Fact]
	public async Task Guard_EmptyOptions_RefuseEveryStep()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services(new KubernetesStepOptions());
		IKubernetesSteps steps = Steps(services);
		KubernetesObjectRequestV1 read = new() { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap", Namespace = "apps", Name = "x" };

		_ = await Assert.ThrowsAsync<StepFailureException>(() => steps.GetStatusV1Async(read, cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => steps.DeleteV1Async(read, cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => ApplyAsync(services, "{apiVersion: v1, kind: ConfigMap, metadata: {name: x, namespace: apps}}"));

		Assert.Empty(fake.Server.Requests);
	}

	[Fact]
	public async Task Guard_ADeleteThatIsNotEnabled_IsRefused()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).DeleteV1Async(
			new KubernetesObjectRequestV1 { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap", Namespace = "apps", Name = "x" }, cancellationToken: Ct));

		Assert.Contains("AllowDelete", exception.Message, StringComparison.Ordinal);
		Assert.Empty(fake.Server.Requests);
	}

	[Theory]
	[InlineData("apps/Deployment", true)]
	[InlineData("core/Secret", true)]
	[InlineData("rbac.authorization.k8s.io/Role", true)]
	[InlineData("Secret", false)]
	[InlineData("*/Secret", false)]
	[InlineData("apps/*", false)]
	[InlineData("core/SecretList", false)]
	[InlineData("apps/v1/Deployment", false)]
	public void Guard_AnAllowedKind_NamesGroupAndKind(string entry, bool valid) =>
		Assert.Equal(valid, KubernetesGuard.IsValid(FakeCluster.Allowing(entry)));

	[Theory]
	[InlineData("""{"containers":[{"name":"a","securityContext":{"privileged":true}}]}""", "AllowPrivilegedPods")]
	[InlineData("""{"initContainers":[{"name":"a","securityContext":{"privileged":"yes"}}]}""", "AllowPrivilegedPods")]
	[InlineData("""{"volumes":[{"name":"v","hostPath":{"path":"/"}}]}""", "AllowPrivilegedPods")]
	[InlineData("""{"hostNetwork":true}""", "AllowPrivilegedPods")]
	[InlineData("""{"hostPID":true}""", "AllowPrivilegedPods")]
	[InlineData("""{"hostIPC":true}""", "AllowPrivilegedPods")]
	[InlineData("""{"securityContext":{"windowsOptions":{"hostProcess":true}}}""", "AllowPrivilegedPods")]
	[InlineData("""{"containers":[{"name":"a","securityContext":{"capabilities":{"add":["SYS_ADMIN"]}}}]}""", "AllowPrivilegedPods")]
	[InlineData("""{"containers":[{"name":"a","securityContext":{"procMount":"Unmasked"}}]}""", "AllowPrivilegedPods")]
	[InlineData("""{"containers":[{"name":"a","env":[{"name":"P","valueFrom":{"secretKeyRef":{"name":"s","key":"k"}}}]}]}""", "AllowSecretReferences")]
	[InlineData("""{"containers":[{"name":"a","envFrom":[{"secretRef":{"name":"s"}}]}]}""", "AllowSecretReferences")]
	[InlineData("""{"volumes":[{"name":"v","secret":{"secretName":"s"}}]}""", "AllowSecretReferences")]
	[InlineData("""{"volumes":[{"name":"v","projected":{"sources":[{"secret":{"name":"s"}}]}}]}""", "AllowSecretReferences")]
	[InlineData("""{"volumes":[{"name":"v","csi":{"driver":"d","nodePublishSecretRef":{"name":"s"}}}]}""", "AllowSecretReferences")]
	[InlineData("""{"imagePullSecrets":[{"name":"s"}]}""", "AllowSecretReferences")]
	public void Guard_APodSpecThatReachesTheHostOrASecret_IsRefusedInEveryTemplate(string spec, string expected)
	{
		// The pod itself, the template of a workload and the one of a cron job
		foreach (string json in (string[])[
			"{\"kind\":\"Pod\",\"spec\":" + spec + "}",
			"{\"kind\":\"Deployment\",\"spec\":{\"template\":{\"spec\":" + spec + "}}}",
			"{\"kind\":\"CronJob\",\"spec\":{\"jobTemplate\":{\"spec\":{\"template\":{\"spec\":" + spec + "}}}}}"])
		{
			// A part of a manifest, so that the token rule, which would refuse most of these by itself, stays out of it
			StepFailureException exception = Assert.Throws<StepFailureException>(
				() => KubernetesGuard.Workload(FakeCluster.Allowing(), JsonNode.Parse(json)!.AsObject(), "apps", complete: false));
			Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData("""{"kind":"ConfigMap","data":{"hostPath":"/x","privileged":"true"}}""")]
	[InlineData("""{"kind":"Secret","stringData":{"secretName":"x"}}""")]
	[InlineData("""{"kind":"Ingress","spec":{"tls":[{"secretName":"cert"}]}}""")]
	[InlineData("""{"kind":"Pod","spec":{"automountServiceAccountToken":false,"hostNetwork":false,"containers":[{"name":"a","securityContext":{"privileged":false,"capabilities":{"drop":["ALL"]}}}]}}""")]
	public void Guard_TextOfTheAuthorAndHarmlessSettings_Pass(string json) =>
		KubernetesGuard.Workload(FakeCluster.Allowing(), JsonNode.Parse(json)!.AsObject(), "apps", complete: true);

	[Fact]
	public void Guard_TheOptions_CanAllowBoth()
	{
		KubernetesStepOptions options = FakeCluster.Allowing();
		options.AllowPrivilegedPods = true;
		options.AllowSecretReferences = true;
		options.AllowedServiceAccounts.Add("apps/default");

		KubernetesGuard.Workload(options, JsonNode.Parse("""{"kind":"Pod","spec":{"hostNetwork":true,"volumes":[{"secret":{"secretName":"s"}}]}}""")!.AsObject(), "apps", complete: true);
	}

	// A file mode with a leading zero is octal, an alias bomb and a merge key are refused
	[Fact]
	public void Guard_AManifest_IsReadAsKubernetesReadsIt()
	{
		JsonObject read = Assert.Single(KubernetesManifest.Read("a: 0644\nb: '0644'\nc: true\nd: 'true'\ne: ~\nf: 1.5\ng: v1\n"));

		Assert.Equal("""{"a":420,"b":"0644","c":true,"d":"true","e":null,"f":1.5,"g":"v1"}""", read.ToJsonString());
		_ = Assert.Throws<StepFailureException>(() => KubernetesManifest.Read("a: &a {x: 1}\nb: {<<: *a}\n"));
		_ = Assert.Throws<StepFailureException>(() => KubernetesManifest.Read("a: 1\na: 2\n"));

		// The parser throws more than its own exception type on some texts
		_ = Assert.Throws<StepFailureException>(() => KubernetesManifest.Read("spec: {a: 1,\nb: {c: [d]}}\n"));
		_ = Assert.Throws<StepFailureException>(() => KubernetesManifest.Read(
			"a: &a [x,x,x,x,x,x,x,x,x]\n" + string.Concat("bcdefgh".Select(static (name, i) => $"{name}: &{name} [{string.Join(',', Enumerable.Repeat("*" + (i == 0 ? 'a' : "bcdefgh"[i - 1]), 9))}]\n"))));
	}

	[Fact]
	public async Task Guard_AnotherStep_IsRefusedTheConnection()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(async () => await services.GetRequiredService<IConnectionSource>()
			.GetForStepAsync("k8s", "Http/Send", Ct).ConfigureAwait(true));

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, exception.Reason);
	}

	private static IKubernetesSteps Steps(ServiceProvider services) => services.GetRequiredService<IKubernetesSteps>();

	private static Task<KubernetesApplyResultV1> ApplyAsync(ServiceProvider services, string manifest) =>
		Steps(services).ApplyV1Async(new KubernetesApplyRequestV1 { Cluster = "k8s", Manifest = manifest }, cancellationToken: Ct);
}
