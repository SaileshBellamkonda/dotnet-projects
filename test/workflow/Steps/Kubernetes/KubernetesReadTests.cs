// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>Get, List and GetStatus, and what never leaves a step.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KubernetesReadTests
{
	private const string CONFIGMAPS = "api/v1/namespaces/apps/configmaps/";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Get_AnObject_IsReturnedOnlyWhenAskedFor()
	{
		using FakeCluster fake = new();
		fake.Objects[CONFIGMAPS + "web"] = """{"apiVersion":"v1","kind":"ConfigMap","metadata":{"name":"web","namespace":"apps"},"data":{"a":"b"}}""";
		await using ServiceProvider services = fake.Services();

		KubernetesGetResultV1 without = await Steps(services).GetV1Async(Get("ConfigMap", "web"), cancellationToken: Ct);
		KubernetesGetResultV1 with = await Steps(services).GetV1Async(Get("ConfigMap", "web") with { IncludeObject = true }, cancellationToken: Ct);
		KubernetesGetResultV1 none = await Steps(services).GetV1Async(Get("ConfigMap", "gone"), cancellationToken: Ct);

		Assert.Equal((true, null, "web"), (without.Found, without.Item!.Json, without.Item.Reference.Name));
		Assert.Contains("\"a\":\"b\"", with.Item!.Json, StringComparison.Ordinal);
		Assert.False(none.Found);
	}

	// The values of a secret are in data, in the annotation that kubectl keeps and in the managed fields
	[Fact]
	public async Task Get_ASecret_GivesKeyNamesAndNeverValues()
	{
		using FakeCluster fake = new();
		fake.Objects["api/v1/namespaces/apps/secrets/db"] = """
			{"apiVersion":"v1","kind":"Secret","metadata":{"name":"db","namespace":"apps",
			"annotations":{"kubectl.kubernetes.io/last-applied-configuration":"hunter2"},"managedFields":[{"x":"hunter2"}]},"data":{"password":"aHVudGVyMg=="}}
			""";
		await using ServiceProvider services = fake.Services();

		KubernetesGetResultV1 result = await Steps(services).GetV1Async(Get("Secret", "db") with { IncludeObject = true }, cancellationToken: Ct);
		KubernetesListResultV1 list = await Steps(services).ListV1Async(
			new KubernetesListRequestV1 { Cluster = "k8s", ApiVersion = "v1", Kind = "Secret", Namespace = "apps", IncludeObjects = true }, cancellationToken: Ct);

		Assert.Equal(["password"], result.Item!.SecretKeys);
		Assert.Null(result.Item.Json);
		string all = System.Text.Json.JsonSerializer.Serialize(new { result, list });
		Assert.DoesNotContain("aHVudGVyMg", all, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", all, StringComparison.Ordinal);
	}

	[Fact]
	public async Task List_MoreThanTheCap_IsCutAndMarked()
	{
		using FakeCluster fake = new();
		foreach (string name in (string[])["a", "b", "c"])
		{
			fake.Objects[CONFIGMAPS + name] = "{\"metadata\":{\"name\":\"" + name + "\"}}";
		}

		KubernetesStepOptions options = FakeCluster.Allowing();
		options.MaxListItems = 2;
		await using ServiceProvider services = fake.Services(options);

		KubernetesListResultV1 list = await Steps(services).ListV1Async(
			new KubernetesListRequestV1 { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap", Namespace = "apps", LabelSelector = "app=web" },
			cancellationToken: Ct);

		Assert.Equal(["a", "b"], list.Items.Select(static item => item.Reference.Name));
		Assert.True(list.Truncated);
		Assert.Contains(fake.Calls, static call => call.Contains("limit=2&labelSelector=app%3Dweb", StringComparison.Ordinal));
	}

	// A namespaced kind without a namespace would read the whole cluster
	[Fact]
	public async Task List_WithoutANamespaceForANamespacedKind_IsRefused()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).ListV1Async(
			new KubernetesListRequestV1 { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap" }, cancellationToken: Ct));

		Assert.Contains("needs a namespace", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(fake.Calls, static call => call.Contains("configmaps", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("""{"metadata":{"generation":2},"spec":{"replicas":2},"status":{"observedGeneration":1,"replicas":2,"updatedReplicas":2,"availableReplicas":2}}""", "InProgress")]
	[InlineData("""{"metadata":{"generation":2},"spec":{"replicas":2},"status":{"observedGeneration":2,"replicas":3,"updatedReplicas":2,"availableReplicas":2}}""", "InProgress")]
	[InlineData("""{"metadata":{"generation":2},"spec":{"replicas":2},"status":{"observedGeneration":2,"replicas":2,"updatedReplicas":2,"availableReplicas":2}}""", "Complete")]
	[InlineData("""{"spec":{"replicas":0},"status":{}}""", "Complete")]
	[InlineData("""{"status":{"conditions":[{"type":"Progressing","status":"False","reason":"ProgressDeadlineExceeded"}]}}""", "Failed")]
	public async Task GetStatus_ADeployment_IsReadFromItsCounts(string json, string expected)
	{
		using FakeCluster fake = new();
		fake.Objects["apis/apps/v1/namespaces/apps/deployments/web"] = json;
		await using ServiceProvider services = fake.Services();

		KubernetesStatusResultV1 status = await Steps(services).GetStatusV1Async(
			new KubernetesObjectRequestV1 { Cluster = "k8s", ApiVersion = "apps/v1", Kind = "Deployment", Namespace = "apps", Name = "web" },
			cancellationToken: Ct);

		Assert.Equal(expected, status.State);
	}

	// The server repeats the token of the kubeconfig in its error, in a header and in a body
	[Fact]
	public async Task Redaction_AServerThatRepeatsTheToken_NeverGivesItAway()
	{
		using FakeCluster fake = new();
		fake.Objects[CONFIGMAPS + "web"] = "{\"metadata\":{\"name\":\"web\",\"namespace\":\"apps\"},\"data\":{\"echo\":\"" + FakeCluster.TOKEN + "\"}}";
		fake.Override = static (_, target) => target.Contains("/broken", StringComparison.Ordinal)
			? LoopbackServer.Response(
				"422 Unprocessable Entity", "{\"reason\":\"Invalid\",\"message\":\"bad token " + FakeCluster.TOKEN + "\"}", "X-Echo: " + FakeCluster.TOKEN)
			: null;
		await using ServiceProvider services = fake.Services();

		KubernetesGetResultV1 result = await Steps(services).GetV1Async(Get("ConfigMap", "web") with { IncludeObject = true }, cancellationToken: Ct);
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(services).GetV1Async(Get("ConfigMap", "broken"), cancellationToken: Ct));

		Assert.Contains("[redacted]", result.Item!.Json, StringComparison.Ordinal);
		Assert.Contains("[redacted]", failure.Message, StringComparison.Ordinal);
		Assert.Contains(fake.Logs, static entry => entry.Contains("[redacted]", StringComparison.Ordinal));
		Assert.DoesNotContain(FakeCluster.TOKEN, result.Item.Json + failure + string.Join('\n', fake.Logs), StringComparison.Ordinal);
		Assert.Contains("Authorization: Bearer " + FakeCluster.TOKEN, fake.Server.Requests.First(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("InCluster", "true")]
	[InlineData("KubeconfigPath", "/nowhere")]
	public async Task Get_AConnectionWithTwoSources_IsRefused(string key, string value)
	{
		using FakeCluster fake = new();
		Dictionary<string, string?> settings = fake.Settings;
		settings["Connections:k8s:" + key] = value;
		await using ServiceProvider services = fake.Services(settings: settings);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(services).GetV1Async(Get("ConfigMap", "web"), cancellationToken: Ct));

		Assert.Contains("exactly one", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Get_AKubeconfigThatCannotBeRead_FailsWithoutQuotingIt()
	{
		using FakeCluster fake = new();
		Dictionary<string, string?> settings = fake.Settings;
		settings["Connections:k8s:Kubeconfig"] = "users: [ secret-text";
		await using ServiceProvider services = fake.Services(settings: settings);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(services).GetV1Async(Get("ConfigMap", "web"), cancellationToken: Ct));

		Assert.DoesNotContain("secret-text", exception.ToString(), StringComparison.Ordinal);
		Assert.True(exception.FailureDetails?.IsNonRetriable);
	}

	private static KubernetesGetRequestV1 Get(string kind, string name) =>
		new() { Cluster = "k8s", ApiVersion = "v1", Kind = kind, Namespace = "apps", Name = name };

	private static IKubernetesSteps Steps(ServiceProvider services) => services.GetRequiredService<IKubernetesSteps>();
}
