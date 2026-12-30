// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>Reading, cancelling and the output of jobs, which have to belong to an allowed template.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnsibleJobTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task GetJob_OfAnAllowedTemplate_GivesItsState()
	{
		using FakeController fake = new() { Status = "running" };
		await using ServiceProvider services = fake.Services();

		AnsibleJobResultV1 job = await Steps(services).GetJobV1Async(Job(), cancellationToken: Ct);
		AnsibleJobResultV1 workflow = await Steps(services).GetJobV1Async(Job() with { JobId = 43, IsWorkflowJob = true }, cancellationToken: Ct);

		Assert.Equal((42, 7, "running", false), (job.JobId, job.TemplateId, job.Status, job.Finished));
		Assert.Equal((43, 9), (workflow.JobId, workflow.TemplateId));
		Assert.Equal(["GET jobs/42/", "GET workflow_jobs/43/"], fake.Calls);
	}

	// A job of another template and a job that is not there give the same answer, so that ids cannot be probed
	[Theory]
	[InlineData("200 OK", """{"id":42,"status":"successful","job_template":8}""")]
	[InlineData("200 OK", """{"id":42,"status":"successful"}""")]
	[InlineData("404 Not Found", """{"detail":"Not found."}""")]
	public async Task GetJob_OfAnotherTemplate_IsRefusedByEveryStep(string status, string body)
	{
		using FakeController fake = new() { Override = (_, _) => LoopbackServer.Response(status, body) };
		await using ServiceProvider services = fake.Services();

		StepFailureException read = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetJobV1Async(Job(), cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).CancelJobV1Async(Job(), cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => Steps(services).GetJobOutputV1Async(new AnsibleOutputRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct));

		Assert.Contains("allowed template", read.Message, StringComparison.Ordinal);
		Assert.All(fake.Calls, static call => Assert.Equal("GET jobs/42/", call));
	}

	[Theory]
	[InlineData("running", true)]
	[InlineData("pending", true)]
	[InlineData("successful", false)]
	[InlineData("canceled", false)]
	public async Task Cancel_AsksOnlyForAJobThatRuns(string status, bool requested)
	{
		using FakeController fake = new() { Status = status };
		await using ServiceProvider services = fake.Services();

		AnsibleCancelResultV1 result = await Steps(services).CancelJobV1Async(Job(), cancellationToken: Ct);

		Assert.Equal((requested, status), (result.Requested, result.Status));
		Assert.Equal(requested, fake.Calls.Contains("POST jobs/42/cancel/"));
	}

	// The job ended between the read and the cancel
	[Fact]
	public async Task Cancel_AJobThatEndedMeanwhile_Succeeds()
	{
		using FakeController fake = new() { Status = "running" };
		fake.Override = (method, _) =>
		{
			if (method != "POST")
			{
				return null;
			}

			fake.Status = "successful";
			return LoopbackServer.Response("405 Method Not Allowed");
		};
		await using ServiceProvider services = fake.Services();

		AnsibleCancelResultV1 result = await Steps(services).CancelJobV1Async(Job(), cancellationToken: Ct);

		Assert.False(result.Requested);
	}

	[Fact]
	public async Task Output_IsTheEnd_AndMarkedWhenCut()
	{
		using FakeController fake = new() { Output = new string('a', 200_000) + "THE END" };
		AnsibleStepOptions options = FakeController.Allowing();
		options.MaxOutputLength = 10;
		await using ServiceProvider services = fake.Services(options);
		AnsibleOutputRequestV1 request = new() { Connection = "awx", JobId = 42 };

		AnsibleOutputResultV1 output = await Steps(services).GetJobOutputV1Async(request, cancellationToken: Ct);
		AnsibleOutputResultV1 omitted = await Steps(services).GetJobOutputV1Async(request with { OmitOutput = true }, cancellationToken: Ct);

		Assert.Equal(("aaaTHE END", true), (output.Output, output.Truncated));
		Assert.Null(omitted.Output);
		Assert.Contains("GET jobs/42/stdout/?format=txt_download", fake.Calls);
		Assert.Single(fake.Calls, static call => call.Contains("stdout", StringComparison.Ordinal));
	}

	// The connection reads 1 MiB unless it says otherwise; a longer output says nothing about the job
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Output_LargerThanTheConnectionReads_IsLeftOutAndMarked(bool announced)
	{
		using FakeController fake = new();
		string large = new('a', 3000);
		fake.Override = (_, target) => !target.Contains("stdout", StringComparison.Ordinal) ? null
			: announced ? LoopbackServer.Response("200 OK", large) : "HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n" + large;
		Dictionary<string, string?> settings = fake.Settings;
		settings["Connections:awx:MaxResponseBytes"] = "2000";
		await using ServiceProvider services = fake.Services(settings: settings);

		AnsibleOutputResultV1 output = await Steps(services).GetJobOutputV1Async(
			new AnsibleOutputRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: Ct);

		Assert.Equal((null, true, true), (output.Output, output.Truncated, output.OutputTooLarge));
	}

	// Any other answer that is too large is a failure that says so
	[Fact]
	public async Task GetJob_AnAnswerLargerThanTheConnectionReads_SaysSo()
	{
		using FakeController fake = new() { Status = new string('a', 3000) };
		Dictionary<string, string?> settings = fake.Settings;
		settings["Connections:awx:MaxResponseBytes"] = "2000";
		await using ServiceProvider services = fake.Services(settings: settings);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => Steps(services).GetJobV1Async(Job(), cancellationToken: Ct));

		Assert.Contains("larger", exception.Message, StringComparison.Ordinal);
		Assert.True(exception.FailureDetails?.IsNonRetriable);
	}

	private static AnsibleJobRequestV1 Job() => new() { Connection = "awx", JobId = 42 };

	private static IAnsibleSteps Steps(ServiceProvider services) => services.GetRequiredService<IAnsibleSteps>();
}
