// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>What a failing or odd controller gives, and which of it is worth another attempt.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnsibleFailureTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("401 Unauthorized", "{\"detail\":\"who\"}", true, "401")]
	[InlineData("403 Forbidden", "{\"detail\":\"may not\"}", true, "may not")]
	[InlineData("502 Bad Gateway", "<html>", false, "502")]
	[InlineData("200 OK", "[1]", false, "no object")]
	[InlineData("200 OK", "<html>", false, "no object")]
	[InlineData("", "", false, "could not be reached")]
	public async Task GetJob_AFailure_IsFinalOrWorthAnotherAttempt(string status, string body, bool final, string expected)
	{
		using FakeController fake = new() { Override = (_, _) => status.Length == 0 ? string.Empty : LoopbackServer.Response(status, body) };
		Dictionary<string, string?> settings = fake.Settings;
		settings["Connections:awx:Retry:MaxRetries"] = "0";
		await using ServiceProvider services = fake.Services(settings: settings);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetJobV1Async(Job(), cancellationToken: Ct));

		Assert.Equal(final, exception.FailureDetails?.IsNonRetriable ?? false);
		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Output_AFailure_Fails()
	{
		using FakeController fake = new();
		fake.Override = static (_, target) => target.Contains("stdout", StringComparison.Ordinal) ? LoopbackServer.Response("404 Not Found", "{}") : null;
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(services).GetJobOutputV1Async(new AnsibleOutputRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct));

		Assert.Contains("404", exception.Message, StringComparison.Ordinal);
	}

	// Neither a missing connection nor a setting that cannot be used changes with another attempt
	[Theory]
	[InlineData("Connections:awx:Type")]
	[InlineData("Connections:awx:BaseAddress")]
	public async Task GetJob_AConnectionThatCannotBeUsed_FailsForGood(string key)
	{
		using FakeController fake = new();
		Dictionary<string, string?> settings = fake.Settings;
		settings[key] = null;
		await using ServiceProvider services = fake.Services(settings: settings);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetJobV1Async(Job(), cancellationToken: Ct));

		Assert.Empty(fake.Server.Requests);
		Assert.True(exception.FailureDetails?.IsNonRetriable);
	}

	[Theory]
	[InlineData("500 Internal Server Error", "{}")]
	[InlineData("405 Method Not Allowed", "{}")]
	public async Task Cancel_ARefusalOfAJobThatStillRuns_Fails(string status, string body)
	{
		using FakeController fake = new() { Status = "running" };
		fake.Override = (method, _) => method == "POST" ? LoopbackServer.Response(status, body) : null;
		await using ServiceProvider services = fake.Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).CancelJobV1Async(Job(), cancellationToken: Ct));
	}

	[Theory]
	[InlineData("{\"status\":\"pending\"}")]
	[InlineData("not json")]
	public async Task Launch_AReplyWithoutAJob_FailsForGood(string reply)
	{
		using FakeController fake = new() { LaunchReply = reply };
		await using ServiceProvider services = fake.Services();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(
			new AnsibleLaunchRequestV1 { Connection = "awx", TemplateId = 7, Limit = "web" }, cancellationToken: Ct));

		Assert.True(exception.FailureDetails?.IsNonRetriable);
		Assert.Contains("not known", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Launch_ASecretThatCannotBeRead_LaunchesNothing()
	{
		using FakeController fake = new();
		AnsibleStepOptions options = FakeController.Allowing();
		options.SecretExtraVariables[7] = new Dictionary<string, string> { ["a"] = "secret:missing:x" };
		await using ServiceProvider services = fake.Services(options);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).LaunchJobV1Async(
			new AnsibleLaunchRequestV1 { Connection = "awx", TemplateId = 7, Limit = "web" }, cancellationToken: Ct));

		Assert.Empty(fake.Server.Requests);
	}

	// The headers arrive, and the connection closes before the whole of the answer does
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnAnswerThatIsCutOff_IsWorthAnotherAttempt(bool output)
	{
		using FakeController fake = new();
		fake.Override = (_, target) => target.Contains("stdout", StringComparison.Ordinal) == output
			? "HTTP/1.1 200 OK\r\nContent-Length: 500\r\nConnection: close\r\n\r\n{"
			: null;
		Dictionary<string, string?> settings = fake.Settings;
		settings["Connections:awx:Retry:MaxRetries"] = "0";
		await using ServiceProvider services = fake.Services(settings: settings);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => output
			? Steps(services).GetJobOutputV1Async(new AnsibleOutputRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct)
			: Steps(services).GetJobV1Async(Job(), cancellationToken: Ct));

		Assert.False(exception.FailureDetails?.IsNonRetriable ?? false);
		Assert.Contains("could not be reached", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Output_ATailThatWouldStartInsideACharacter_LeavesTheCharacterOut()
	{
		using FakeController fake = new() { Output = "ab\U0001F600cd" };
		AnsibleStepOptions options = FakeController.Allowing();
		options.MaxOutputLength = 3;
		await using ServiceProvider services = fake.Services(options);

		AnsibleOutputResultV1 result = await Steps(services).GetJobOutputV1Async(
			new AnsibleOutputRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct);

		Assert.Equal("cd", result.Output);
		Assert.True(result.Truncated);
	}

	// A step that is cancelled while the controller answers ends as cancelled, not as a failure of the step
	[Fact]
	public async Task GetJob_ACancellationWhileTheControllerAnswers_IsNotAFailureOfTheStep()
	{
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		using FakeController fake = new();
		fake.Override = (_, _) =>
		{
			cancel.Cancel();
			return string.Empty;
		};
		await using ServiceProvider services = fake.Services();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Steps(services).GetJobV1Async(Job(), cancellationToken: cancel.Token));
	}

	private static AnsibleJobRequestV1 Job() => new() { Connection = "awx", JobId = 42 };

	private static IAnsibleSteps Steps(ServiceProvider services) => services.GetRequiredService<IAnsibleSteps>();
}
