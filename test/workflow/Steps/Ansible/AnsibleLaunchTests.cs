// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Steps.Ansible.Internal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>What a launch may pass, what is read from the template first, and that nothing is launched when a check fails.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnsibleLaunchTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Launch_AnAllowedTemplate_ReadsItsSettingsAndPosts()
	{
		using FakeController fake = new();
		await using ServiceProvider services = fake.Services();

		AnsibleLaunchResultV1 result = await Steps(services).LaunchJobV1Async(Launch(version: "1.2"), cancellationToken: Ct);

		Assert.Equal((42, "pending"), (result.JobId, result.Status));
		Assert.Equal(["GET job_templates/7/", "GET job_templates/7/launch/", "POST job_templates/7/launch/"], fake.Calls);
		Assert.EndsWith("""{"limit":"web","extra_vars":{"version":"1.2"}}""", fake.Server.Requests.Last(), StringComparison.Ordinal);
		Assert.Contains("Authorization: Bearer " + FakeController.TOKEN, fake.Server.Requests.Last(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Launch_AWorkflowTemplate_UsesItsOwnPathAndList()
	{
		using FakeController fake = new();
		await using ServiceProvider services = fake.Services();

		AnsibleLaunchResultV1 result = await Steps(services).LaunchWorkflowJobV1Async(Launch() with { TemplateId = 9 }, cancellationToken: Ct);
		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchWorkflowJobV1Async(Launch(), cancellationToken: Ct));

		Assert.Equal(43, result.JobId);
		Assert.Contains("POST workflow_job_templates/9/launch/", fake.Calls);
		Assert.Equal(2, fake.Server.Requests.Count);
	}

	// The template, the limit and the variable are each refused before any request
	[Theory]
	[InlineData(8, "web", "version", "template")]
	[InlineData(7, "db", "version", "AllowedLimits")]
	[InlineData(7, "web", "ansible_ssh_common_args", "AllowedExtraVariables")]
	[InlineData(7, null, "version", "limit")]
	[InlineData(7, " ", "version", "AllowedLimits")]
	public async Task Launch_SomethingNotAllowed_SendsNothing(int template, string? limit, string variable, string expected)
	{
		using FakeController fake = new();
		await using ServiceProvider services = fake.Services();
		AnsibleLaunchRequestV1 request = Launch() with { TemplateId = template, Limit = limit, ExtraVariables = Variables((variable, "x")) };

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(request, cancellationToken: Ct));

		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
		Assert.True(exception.FailureDetails?.IsNonRetriable);
		Assert.Empty(fake.Server.Requests);
	}

	[Fact]
	public async Task Launch_EmptyOptions_RefuseEveryStep()
	{
		using FakeController fake = new();
		await using ServiceProvider services = fake.Services(new AnsibleStepOptions());
		AnsibleJobRequestV1 job = new() { Connection = "awx", JobId = 42 };

		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(Launch(), cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetJobV1Async(job, cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).CancelJobV1Async(job, cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(services).GetJobOutputV1Async(new AnsibleOutputRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct));

		Assert.Empty(fake.Server.Requests);
	}

	// An empty limit list refuses every launch, except of a template that is named as one without a limit
	[Fact]
	public async Task Launch_WithoutALimit_NeedsTheTemplateToBeNamed()
	{
		using FakeController fake = new();
		AnsibleStepOptions options = FakeController.Allowing();
		options.AllowedLimits.Clear();
		await using ServiceProvider services = fake.Services(options);
		AnsibleLaunchRequestV1 request = Launch() with { Limit = null };

		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(request, cancellationToken: Ct));
		Assert.Empty(fake.Server.Requests);
		options.TemplatesWithoutLimit.Add(7);
		_ = await Steps(services).LaunchJobV1Async(request, cancellationToken: Ct);
		Assert.Contains("POST job_templates/7/launch/", fake.Calls);
	}

	[Theory]
	[InlineData("""{"ask_limit_on_launch":false,"ask_variables_on_launch":true}""", "version")]
	[InlineData("""{"ask_limit_on_launch":true,"ask_variables_on_launch":false}""", "version")]
	[InlineData("""{"ask_limit_on_launch":true,"ask_variables_on_launch":false,"survey_enabled":true}""", "other")]
	public async Task Launch_WhatTheTemplateWouldIgnore_LaunchesNothing(string settings, string variable)
	{
		using FakeController fake = new() { LaunchSettings = settings };
		AnsibleStepOptions options = FakeController.Allowing();
		options.AllowedExtraVariables.Add("other");
		await using ServiceProvider services = fake.Services(options);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(services).LaunchJobV1Async(Launch() with { ExtraVariables = Variables((variable, "x")) }, cancellationToken: Ct));

		Assert.Contains("ignore", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(fake.Calls, static call => call.StartsWith("POST", StringComparison.Ordinal));
	}

	[Fact]
	public async Task Launch_AVariableOfTheSurvey_IsAccepted()
	{
		using FakeController fake = new() { LaunchSettings = """{"ask_limit_on_launch":true,"ask_variables_on_launch":false,"survey_enabled":true}""" };
		await using ServiceProvider services = fake.Services();

		_ = await Steps(services).LaunchJobV1Async(Launch(version: "2"), cancellationToken: Ct);

		Assert.Contains("GET job_templates/7/survey_spec/", fake.Calls);
	}

	// The job runs without the limit by then, so it is stopped
	[Fact]
	public async Task Launch_AReplyWithIgnoredFields_CancelsTheJobAndFails()
	{
		using FakeController fake = new() { LaunchReply = """{"job":42,"status":"pending","ignored_fields":{"limit":"web"}}""" };
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(Launch(), cancellationToken: Ct));

		Assert.Contains("42", exception.Message, StringComparison.Ordinal);
		Assert.True(exception.FailureDetails?.IsNonRetriable);
		Assert.Contains("POST jobs/42/cancel/", fake.Calls);
	}

	// Whether a job was launched is not known, so nothing sends it again: not the connection and not the step
	[Theory]
	[InlineData("503 Service Unavailable")]
	[InlineData("429 Too Many Requests")]
	[InlineData("")]
	public async Task Launch_ALostReply_IsNeverSentAgain(string status)
	{
		using FakeController fake = new();
		fake.Override = (method, _) => method == "POST" ? status.Length == 0 ? string.Empty : LoopbackServer.Response(status, "", "Retry-After: 0") : null;
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(Launch(), cancellationToken: Ct));

		Assert.True(exception.FailureDetails?.IsNonRetriable);
		_ = Assert.Single(fake.Calls, static call => call.StartsWith("POST", StringComparison.Ordinal));
	}

	[Fact]
	public async Task Launch_TheSecretVariablesOfTheTemplate_AreAddedAndCannotBePassed()
	{
		using FakeController fake = new();
		AnsibleStepOptions options = FakeController.Allowing();
		options.SecretExtraVariables[7] = new Dictionary<string, string> { ["db_password"] = "secret:test:db" };
		options.AllowedExtraVariables.Add("db_password");
		await using ServiceProvider services = fake.Services(options);

		_ = await Steps(services).LaunchJobV1Async(Launch(), cancellationToken: Ct);
		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(services).LaunchJobV1Async(Launch() with { ExtraVariables = Variables(("DB_Password", "mine")) }, cancellationToken: Ct));

		Assert.Contains("secret", exception.Message, StringComparison.Ordinal);
		using JsonDocument sent = JsonDocument.Parse(Body(fake.Server.Requests.Last()));
		Assert.Equal(FakeController.SECRET, sent.RootElement.GetProperty("extra_vars").GetProperty("db_password").GetString());
		Assert.Equal(3, fake.Server.Requests.Count);
	}

	[Fact]
	public async Task Launch_AConnectionOfAnotherType_IsRefused()
	{
		using FakeController fake = new();
		Dictionary<string, string?> settings = fake.Settings;
		settings["Connections:awx:Type"] = "http";
		await using ServiceProvider services = fake.Services(settings: settings);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(Launch(), cancellationToken: Ct));

		Assert.Empty(fake.Server.Requests);
	}

	[Fact]
	public async Task Launch_AnotherStep_IsRefusedTheConnection()
	{
		using FakeController fake = new();
		await using ServiceProvider services = fake.Services();

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(async () => await services.GetRequiredService<IConnectionSource>()
			.GetForStepAsync("awx", "Http/Send", Ct).ConfigureAwait(true));

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, exception.Reason);
	}

	// The controller repeats the token and the secret variable in its output, in a header and in its error
	[Fact]
	public async Task GetJob_AndOutput_NeverGiveASecretAway()
	{
		using FakeController fake = new() { Status = "echo " + FakeController.TOKEN };
		string escaped = JsonSerializer.Serialize(FakeController.SECRET)[1..^1];
		fake.Output = $"token {FakeController.TOKEN} pass {FakeController.SECRET} json {escaped}";
		AnsibleStepOptions options = FakeController.Allowing();
		options.SecretExtraVariables[7] = new Dictionary<string, string> { ["db_password"] = "secret:test:db" };
		await using ServiceProvider services = fake.Services(options);

		AnsibleJobResultV1 job = await Steps(services).GetJobV1Async(new AnsibleJobRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct);
		AnsibleOutputResultV1 output = await Steps(services).GetJobOutputV1Async(
			new AnsibleOutputRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct);
		fake.Override = static (method, _) => method == "POST"
			? LoopbackServer.Response("400 Bad Request", "{\"detail\":\"bad " + FakeController.TOKEN + " " + FakeController.SECRET.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"}",
				"X-Echo: " + FakeController.TOKEN)
			: null;
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(Launch(), cancellationToken: Ct));

		string all = job.Status + output.Output + failure + string.Join('\n', fake.Logs);
		Assert.Equal("token [redacted] pass [redacted] json [redacted]", output.Output);
		Assert.Contains("[redacted]", job.Status, StringComparison.Ordinal);
		Assert.Contains("[redacted]", failure.Message, StringComparison.Ordinal);
		Assert.Contains(fake.Logs, static entry => entry.Contains("[redacted]", StringComparison.Ordinal));
		Assert.DoesNotContain(FakeController.TOKEN, all, StringComparison.Ordinal);
		Assert.DoesNotContain("db-pass-93ab17", all, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("api/v2/", true)]
	[InlineData("", false)]
	[InlineData("/api/v2/", false)]
	[InlineData("api/v2", false)]
	[InlineData("https://other/api/", false)]
	[InlineData("api/../", false)]
	public void Launch_TheApiPrefix_IsARelativePath(string prefix, bool valid)
	{
		AnsibleStepOptions options = FakeController.Allowing();
		options.ApiPrefix = prefix;

		Assert.Equal(valid, AnsibleGuard.IsValid(options));
	}

	// Each slice is a job of its own under a workflow job, which the job steps cannot follow
	[Fact]
	public async Task Launch_ASlicedTemplate_LaunchesNothing()
	{
		using FakeController fake = new() { SliceCount = 3 };
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(Launch(), cancellationToken: Ct));

		Assert.Contains("sliced", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(fake.Calls, static call => call.StartsWith("POST", StringComparison.Ordinal));
	}

	// Should the template be sliced only at the launch, the run is stopped: its id is not one of a job
	[Fact]
	public async Task Launch_AReplyWithAWorkflowJob_CancelsThatRunAndFails()
	{
		using FakeController fake = new() { LaunchReply = """{"workflow_job":43,"id":43,"status":"pending","ignored_fields":{}}""" };
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(Launch(), cancellationToken: Ct));

		Assert.Contains("workflow job 43", exception.Message, StringComparison.Ordinal);
		Assert.True(exception.FailureDetails?.IsNonRetriable);
		Assert.Contains("POST workflow_jobs/43/cancel/", fake.Calls);
	}

	// A key prints line by line, indented or with other line ends
	[Fact]
	public async Task Launch_AMultiLineSecret_IsReplacedLineByLine()
	{
		using FakeController fake = new() { Output = "a\r\n    first-line-77aa\r\n    second-line-88bb\r\n{\"k\": \"second-line-88bb\\n\"} ok }" };
		AnsibleStepOptions options = FakeController.Allowing();
		options.SecretExtraVariables[7] = new Dictionary<string, string> { ["key"] = "secret:lines:x" };
		await using ServiceProvider services = fake.Services(options);

		AnsibleOutputResultV1 output = await Steps(services).GetJobOutputV1Async(
			new AnsibleOutputRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct);

		Assert.DoesNotContain("line-", output.Output, StringComparison.Ordinal);
		Assert.EndsWith(" ok }", output.Output, StringComparison.Ordinal);
	}

	private static string Body(string request) => request[(request.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];

	private static Dictionary<string, JsonElement> Variables(params (string Name, string Value)[] values) =>
		values.ToDictionary(static entry => entry.Name, static entry => JsonSerializer.SerializeToElement(entry.Value), StringComparer.Ordinal);

	private static AnsibleLaunchRequestV1 Launch(string? version = null) =>
		new() { Connection = "awx", TemplateId = 7, Limit = "web", ExtraVariables = version is null ? null : Variables(("version", version)) };

	private static IAnsibleSteps Steps(ServiceProvider services) => services.GetRequiredService<IAnsibleSteps>();
}
