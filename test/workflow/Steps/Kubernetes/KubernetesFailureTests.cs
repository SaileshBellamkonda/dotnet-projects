// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Kubernetes.Internal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>The connection test, the states of the other kinds, and what a failing cluster gives.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KubernetesFailureTests
{
	private const string CONFIGMAPS = "api/v1/namespaces/apps/configmaps/";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("200 OK", ConnectionFailureReason.None)]
	[InlineData("401 Unauthorized", ConnectionFailureReason.Unauthorized)]
	[InlineData("500 Internal Server Error", ConnectionFailureReason.Rejected)]
	public async Task Test_AConnection_AsksForTheVersion(string status, ConnectionFailureReason reason)
	{
		using FakeCluster fake = new() { Override = (_, _) => LoopbackServer.Response(status, "{}") };

		ConnectionTestResult result = await TestAsync(fake, fake.Settings);

		Assert.Equal((reason == ConnectionFailureReason.None, reason), (result.Succeeded, result.Reason));
		Assert.Contains(fake.Calls, static call => call == "GET /version");
	}

	[Fact]
	public async Task Test_AConnectionThatCannotBeUsedOrReached_SaysWhich()
	{
		// An empty answer closes the connection without a response
		using FakeCluster fake = new() { Override = static (_, _) => string.Empty };
		Dictionary<string, string?> broken = fake.Settings;
		broken["Connections:k8s:Kubeconfig"] = "users: [";
		Assert.Equal(ConnectionFailureReason.RequestRefused, (await TestAsync(fake, broken)).Reason);
		Assert.Equal(ConnectionFailureReason.Unreachable, (await TestAsync(fake, fake.Settings)).Reason);
	}

	[Fact]
	public async Task Get_AKubeconfigFile_WithItsContextAndAPassword_IsUsedAndRedacted()
	{
		using FakeCluster fake = new();
		fake.Objects[CONFIGMAPS + "web"] = "{\"metadata\":{\"name\":\"web\"},\"data\":{\"echo\":\"pass-7f3a9b\"}}";
		string path = Path.GetTempFileName();
		try
		{
			await File.WriteAllTextAsync(path, fake.Kubeconfig
				.Replace("token: " + FakeCluster.TOKEN, "username: u, password: pass-7f3a9b", StringComparison.Ordinal)
				.Replace("current-context: test", "current-context: missing", StringComparison.Ordinal), Ct).ConfigureAwait(true);
			await using ServiceProvider services = fake.Services(settings: new Dictionary<string, string?>
			{
				["Connections:k8s:Type"] = "kubernetes",
				["Connections:k8s:KubeconfigPath"] = path,
				["Connections:k8s:Context"] = "test",
			});

			KubernetesGetResultV1 result = await Steps(services).GetV1Async(Get("web") with { IncludeObject = true }, cancellationToken: Ct);

			Assert.Contains("[redacted]", result.Item!.Json, StringComparison.Ordinal);
			Assert.DoesNotContain("pass-7f3a9b", result.Item.Json, StringComparison.Ordinal);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData("Connections:k8s:Type", "http")]
	[InlineData("Connections:k8s:Kubeconfig", null)]
	public async Task Get_AConnectionThatIsNoCluster_IsRefused(string key, string? value)
	{
		using FakeCluster fake = new();
		Dictionary<string, string?> settings = fake.Settings;
		settings[key] = value;
		await using ServiceProvider services = fake.Services(settings: settings);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetV1Async(Get("web"), cancellationToken: Ct));

		Assert.True(exception.FailureDetails?.IsNonRetriable);
		Assert.Empty(fake.Server.Requests);
	}

	[Theory]
	[InlineData("403 Forbidden", "{\"reason\":\"Forbidden\",\"message\":\"may not\"}", true, "403 Forbidden: may not")]
	[InlineData("429 Too Many Requests", "slow down", false, "429")]
	[InlineData("503 Service Unavailable", "[1]", false, "503")]
	[InlineData("200 OK", "not json", false, "no object")]
	[InlineData("200 OK", "[1]", false, "no object")]
	public async Task Get_AnAnswerThatIsNoObject_FailsForGoodOrForAnotherAttempt(string status, string body, bool final, string expected)
	{
		using FakeCluster fake = new() { Override = (_, _) => LoopbackServer.Response(status, body) };
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetV1Async(Get("web"), cancellationToken: Ct));

		Assert.Equal(final, exception.FailureDetails?.IsNonRetriable ?? false);
		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
	}

	// The message of an error about a secret can repeat its values
	[Fact]
	public async Task Apply_AFailureAboutASecret_GivesTheReasonOnly()
	{
		using FakeCluster fake = new();
		fake.Override = static (method, _) => method == "PATCH"
			? LoopbackServer.Response("422 Unprocessable Entity", "{\"reason\":\"Invalid\",\"message\":\"value hunter2\"}")
			: null;
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).ApplyV1Async(
			new KubernetesApplyRequestV1 { Cluster = "k8s", Namespace = "apps", Manifest = "{apiVersion: v1, kind: Secret, metadata: {name: s}}" },
			cancellationToken: Ct));

		Assert.Contains("Invalid", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", exception.ToString() + string.Join('\n', fake.Logs), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("500 Internal Server Error")]
	[InlineData("403 Forbidden")]
	public async Task Delete_ARefusalOfTheCluster_Fails(string status)
	{
		using FakeCluster fake = new();
		fake.Override = (method, _) => method == "DELETE" ? LoopbackServer.Response(status, "{}") : null;
		KubernetesStepOptions options = FakeCluster.Allowing();
		options.AllowDelete = true;
		await using ServiceProvider services = fake.Services(options);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).DeleteV1Async(
			new KubernetesObjectRequestV1 { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap", Namespace = "apps", Name = "a" }, cancellationToken: Ct));
	}

	[Theory]
	[InlineData("batch/Job", "{}", "InProgress")]
	[InlineData("core/Pod", "{\"status\":{\"phase\":\"Succeeded\"}}", "Complete")]
	[InlineData("core/Pod", "{\"status\":{\"phase\":\"Failed\",\"reason\":\"Evicted\"}}", "Failed")]
	[InlineData("core/Pod", "{}", "InProgress")]
	[InlineData("apps/StatefulSet", "{\"status\":{\"replicas\":1,\"updatedReplicas\":1,\"readyReplicas\":1}}", "Complete")]
	[InlineData("apps/ReplicaSet", "{\"spec\":{\"replicas\":2},\"status\":{\"replicas\":2,\"readyReplicas\":1}}", "InProgress")]
	[InlineData("apps/DaemonSet", "{\"status\":{\"desiredNumberScheduled\":2,\"updatedNumberScheduled\":2,\"numberAvailable\":2}}", "Complete")]
	[InlineData("apps/DaemonSet", "{\"status\":{}}", "InProgress")]
	[InlineData("apps/Deployment", "{}", "InProgress")]
	[InlineData("core/ConfigMap", "{}", "Complete")]
	[InlineData("example.com/Thing", "{\"status\":{\"conditions\":[{\"type\":\"Ready\",\"status\":\"True\"}]}}", "Complete")]
	[InlineData("example.com/Thing", "{\"status\":{\"conditions\":[{\"type\":\"Ready\",\"status\":\"False\"}]}}", "InProgress")]
	public void GetStatus_EachKind_IsReadByItsOwnRule(string kind, string json, string expected) =>
		Assert.Equal(expected, KubernetesStatus.Of(kind, JsonNode.Parse(json)!.AsObject()).State);

	[Fact]
	public async Task GetStatus_AnObjectThatIsNotThere_IsNotFound()
	{
		using FakeCluster fake = new();
		await using ServiceProvider services = fake.Services();

		KubernetesStatusResultV1 status = await Steps(services).GetStatusV1Async(
			new KubernetesObjectRequestV1 { Cluster = "k8s", ApiVersion = "v1", Kind = "Pod", Namespace = "apps", Name = "gone" }, cancellationToken: Ct);

		Assert.False(status.Found);
	}

	private static async Task<ConnectionTestResult> TestAsync(FakeCluster fake, Dictionary<string, string?> settings)
	{
		using ServiceProvider services = fake.Services(settings: settings);
		ConnectionDefinition connection = (await services.GetRequiredService<IConnectionSource>().GetAsync("k8s", Ct).ConfigureAwait(true))!;
		KubernetesConnectionTester tester = new(
			services.GetRequiredService<IConnectionSecrets>(), services.GetRequiredService<IConnectionRedactor>(), TimeProvider.System);
		return await tester.TestAsync(connection, Ct).ConfigureAwait(true);
	}

	private static KubernetesGetRequestV1 Get(string name) => new() { Cluster = "k8s", ApiVersion = "v1", Kind = "ConfigMap", Namespace = "apps", Name = name };

	private static IKubernetesSteps Steps(ServiceProvider services) => services.GetRequiredService<IKubernetesSteps>();
}
