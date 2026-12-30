// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Kubernetes.Internal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>The ways round the guards that a review found: a service account, a manifest that grows, an exec plugin and the pods of a job.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KubernetesHardeningTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// The token of an account is what its rights can be used with: a job would print them, or a secret, into its log
	[Theory]
	[InlineData("""{"containers":[{"name":"a"}]}""")]
	[InlineData("""{"serviceAccountName":"admin","automountServiceAccountToken":false,"containers":[{"name":"a"}]}""")]
	[InlineData("""{"serviceAccount":"admin","automountServiceAccountToken":false,"containers":[{"name":"a"}]}""")]
	[InlineData("""{"automountServiceAccountToken":true,"containers":[{"name":"a"}]}""")]
	[InlineData("""{"automountServiceAccountToken":false,"containers":[{"name":"a"}],"volumes":[{"name":"t","projected":{"sources":[{"serviceAccountToken":{"path":"t"}}]}}]}""")]
	public void Guard_APodWithATokenOrAnotherAccount_IsRefusedUnlessTheAccountIsAllowed(string spec)
	{
		JsonObject job = JsonNode.Parse("{\"kind\":\"Job\",\"spec\":{\"template\":{\"spec\":" + spec + "}}}")!.AsObject();
		KubernetesStepOptions elsewhere = FakeCluster.Allowing();
		elsewhere.AllowedServiceAccounts.Add("other/admin");
		elsewhere.AllowedServiceAccounts.Add("other/default");
		KubernetesStepOptions allowed = FakeCluster.Allowing();
		allowed.AllowedServiceAccounts.Add("apps/admin");
		allowed.AllowedServiceAccounts.Add("apps/default");

		_ = Assert.Throws<StepFailureException>(() => KubernetesGuard.Workload(elsewhere, job, "apps", complete: true));
		KubernetesGuard.Workload(allowed, job, "apps", complete: true);
	}

	// A part of a manifest says nothing about the token; the object the server would keep does
	[Fact]
	public void Guard_APartOfAManifest_NeedsNoWordAboutTheToken() => KubernetesGuard.Workload(
		FakeCluster.Allowing(), JsonNode.Parse("""{"kind":"Deployment","spec":{"template":{"spec":{"containers":[{"name":"a","image":"x"}]}}}}""")!.AsObject(),
		"apps", complete: false);

	[Theory]
	[InlineData("web", false)]
	[InlineData("apps/*", false)]
	[InlineData("apps/builder", true)]
	public void Guard_AnAllowedAccount_NamesNamespaceAndName(string entry, bool valid)
	{
		KubernetesStepOptions options = FakeCluster.Allowing();
		options.AllowedServiceAccounts.Add(entry);

		Assert.Equal(valid, KubernetesGuard.IsValid(options));
	}

	[Theory]
	[InlineData("""{"securityContext":{"seccompProfile":{"type":"Unconfined"}}}""")]
	[InlineData("""{"containers":[{"name":"a","securityContext":{"appArmorProfile":{"type":"Unconfined"}}}]}""")]
	[InlineData("""{"securityContext":{"seLinuxOptions":{"type":"spc_t"}}}""")]
	[InlineData("""{"securityContext":{"seLinuxOptions":{"user":"system_u"}}}""")]
	[InlineData("""{"securityContext":{"sysctls":[{"name":"kernel.msgmax","value":"1"}]}}""")]
	[InlineData("""{"containers":[{"name":"a","ports":[{"containerPort":80,"hostPort":80}]}]}""")]
	public void Guard_AnUnconfinedPodOrAHostPort_IsRefused(string spec)
	{
		string[] objects =
		[
			"{\"kind\":\"Pod\",\"spec\":" + spec + "}",
			"{\"kind\":\"Deployment\",\"spec\":{\"template\":{\"spec\":" + spec + "}}}",
		];

		foreach (string json in objects)
		{
			_ = Assert.Throws<StepFailureException>(() => KubernetesGuard.Workload(FakeCluster.Allowing(), JsonNode.Parse(json)!.AsObject(), "apps", complete: false));
		}
	}

	[Theory]
	[InlineData("""{"kind":"Pod","metadata":{"annotations":{"container.apparmor.security.beta.kubernetes.io/a":"unconfined"}}}""")]
	[InlineData("""{"kind":"Deployment","spec":{"template":{"metadata":{"annotations":{"seccomp.security.alpha.kubernetes.io/pod":"unconfined"}}}}}""")]
	[InlineData("""{"kind":"PersistentVolume","spec":{"local":{"path":"/"}}}""")]
	[InlineData("""{"kind":"PersistentVolume","spec":{"hostPath":{"path":"/"}}}""")]
	public void Guard_AnAnnotationOrAVolumeThatReachesTheHost_IsRefused(string json) => _ = Assert.Throws<StepFailureException>(
		() => KubernetesGuard.Workload(FakeCluster.Allowing(), JsonNode.Parse(json)!.AsObject(), "apps", complete: false));

	[Fact]
	public void Guard_TheSettingsOfAConfinedPod_Pass() => KubernetesGuard.Workload(
		FakeCluster.Allowing(), JsonNode.Parse("""
			{"kind":"Pod","spec":{"automountServiceAccountToken":false,"serviceAccountName":"default","securityContext":{"seccompProfile":{"type":"RuntimeDefault"},
			"seLinuxOptions":{"type":"container_t","level":"s0:c1,c2"},"sysctls":[{"name":"net.ipv4.tcp_syncookies","value":"1"}]},
			"containers":[{"name":"a","ports":[{"containerPort":80}]}]}}
			""")!.AsObject(), "apps", complete: true);

	// Aliases repeat one long text far past what the manifest itself holds
	[Fact]
	public void Guard_AManifestThatGrowsThroughAliases_IsRefused()
	{
		string manifest = "a: &a " + new string('x', 300_000) + "\nb: [" + string.Join(',', Enumerable.Repeat("*a", 20)) + "]\n";

		_ = Assert.Throws<StepFailureException>(() => KubernetesManifest.Read(manifest));
	}

	// The plugin gives an expired token first and fails when asked again, with a secret in its error output
	[Fact]
	public async Task Get_AnExecPluginThatFailsToRenewTheToken_FailsWithoutItsWords()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The plugin of this test is a shell script.");
		using FakeCluster fake = new();
		string marker = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
		string script = "if [ -f '" + marker + "' ]; then echo plugin-secret >&2; echo plugin-secret; exit 1; fi; : > '" + marker + "'; "
			+ "echo '{\"apiVersion\":\"client.authentication.k8s.io/v1\",\"kind\":\"ExecCredential\",\"status\":{\"token\":\"t\",\"expirationTimestamp\":\"2000-01-01T00:00:00Z\"}}'";
		string file = marker + ".sh";
		await File.WriteAllTextAsync(file, script, Ct).ConfigureAwait(true);
		Dictionary<string, string?> settings = fake.Settings;
		settings["Connections:k8s:Kubeconfig"] = fake.Kubeconfig.Replace(
			"{token: " + FakeCluster.TOKEN + "}",
			"{exec: {apiVersion: client.authentication.k8s.io/v1, command: /bin/sh, args: ['" + file + "']}}",
			StringComparison.Ordinal);
		try
		{
			await using ServiceProvider services = fake.Services(settings: settings);

			StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => services.GetRequiredService<IKubernetesSteps>().GetV1Async(
				new KubernetesGetRequestV1 { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap", Namespace = "apps", Name = "x" }, cancellationToken: Ct));

			Assert.Contains("credential", exception.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("plugin-secret", exception.ToString() + string.Join('\n', fake.Logs), StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(marker);
			File.Delete(file);
		}
	}

	// Anyone who may create a pod may give it the label of a job
	[Fact]
	public async Task GetLogs_OfAJob_ReadsOnlyThePodsThatTheJobOwns()
	{
		using FakeCluster fake = new();
		fake.Objects["apis/batch/v1/namespaces/apps/jobs/run"] = """{"metadata":{"name":"run","uid":"u-1"}}""";
		fake.Objects["api/v1/namespaces/apps/pods/own"] =
			"""{"metadata":{"name":"own","creationTimestamp":"2026-01-01T00:00:00Z","ownerReferences":[{"uid":"u-1","controller":true}]}}""";
		fake.Objects["api/v1/namespaces/apps/pods/stranger"] = """{"metadata":{"name":"stranger","creationTimestamp":"2026-01-03T00:00:00Z","labels":{"job-name":"run"}}}""";
		await using ServiceProvider services = fake.Services();
		IKubernetesSteps steps = services.GetRequiredService<IKubernetesSteps>();
		KubernetesGetLogsRequestV1 request = new() { Cluster = "k8s", Kind = "Job", Namespace = "apps", Name = "run" };

		_ = await steps.GetLogsV1Async(request, cancellationToken: Ct);
		KubernetesLogsResultV1 gone = await steps.GetLogsV1Async(request with { Name = "none" }, cancellationToken: Ct);

		Assert.Contains(fake.Calls, static call => call.Contains("pods/own/log", StringComparison.Ordinal));
		Assert.DoesNotContain(fake.Calls, static call => call.Contains("pods/stranger", StringComparison.Ordinal));
		Assert.Null(gone.Logs);
	}

	[Fact]
	public async Task Apply_AWorkloadThatWouldMountAToken_IsRefusedAfterTheDryRun()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => services.GetRequiredService<IKubernetesSteps>().ApplyV1Async(
			new KubernetesApplyRequestV1
			{
				Cluster = "k8s",
				Namespace = "apps",
				Manifest = "{apiVersion: apps/v1, kind: Deployment, metadata: {name: web}, spec: {template: {spec: {containers: [{name: web}]}}}}",
			},
			cancellationToken: Ct));

		Assert.Contains("AllowedServiceAccounts", exception.Message, StringComparison.Ordinal);
		Assert.Empty(fake.Objects);
	}
}
