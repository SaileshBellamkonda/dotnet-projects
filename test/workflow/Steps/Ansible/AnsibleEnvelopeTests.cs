// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Ansible.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>The failure envelope, and the cancel of a job that should not run.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnsibleEnvelopeTests
{
	[Fact]
	public async Task AnUnexpectedFailure_KeepsOnlyItsType()
	{
		int failures = 0;
		using MeterListener listener = new();
		listener.InstrumentPublished = static (instrument, subscriber) =>
		{
			if (instrument.Name == "step.ansible_get_job.failures")
			{
				subscriber.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref failures, (int)value));
		listener.Start();
		AnsibleSteps steps = new(new AnsibleController(new Failing(new NotSupportedException("server-text")), null!, null!, null), null!, FakeController.Allowing());

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.GetJobV1Async(
			new AnsibleJobRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: TestContext.Current.CancellationToken));

		Assert.Equal("Ansible/GetJob failed with NotSupportedException.", failure.Message);
		Assert.Null(failure.InnerException);
		Assert.True(failures > 0);
	}

	[Fact]
	public async Task TheCancelOfAnIgnoredLaunch_DoesNotEndWithTheStep()
	{
		using CancellationTokenSource step = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		using FakeController fake = new() { LaunchReply = """{"job":42,"status":"pending","ignored_fields":{"limit":"web"}}""" };
		fake.Override = (method, target) =>
		{
			if (method != "POST" || !target.EndsWith("/cancel/", StringComparison.Ordinal))
			{
				return null;
			}

			step.Cancel();
			Thread.Sleep(200);
			return LoopbackServer.Response("202 Accepted");
		};
		await using ServiceProvider services = fake.Services();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => services.GetRequiredService<IAnsibleSteps>().LaunchJobV1Async(
			new AnsibleLaunchRequestV1 { Connection = "awx", TemplateId = 7, Limit = "web" }, cancellationToken: step.Token));

		Assert.Contains("the cancel was answered 202", failure.Message, StringComparison.Ordinal);
	}

	// A connection that cannot be opened keeps its message, and only a refusal of it stays the same on every attempt
	[Theory]
	[InlineData(ConnectionFailureReason.SecretUnavailable, false)]
	[InlineData(ConnectionFailureReason.AddressBlocked, true)]
	public async Task AConnectionThatCannotBeOpened_IsRetried_OnlyWhenThatCanHelp(ConnectionFailureReason reason, bool final)
	{
		ConnectionException cause = new("awx", reason);
		AnsibleSteps steps = new(new AnsibleController(new Failing(cause), null!, null!, null), null!, FakeController.Allowing());

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.GetJobV1Async(
			new AnsibleJobRequestV1 { Connection = "awx", JobId = 42 }, cancellationToken: TestContext.Current.CancellationToken));

		Assert.Equal(cause.Message, failure.Message);
		Assert.Equal(final, failure.FailureDetails?.IsNonRetriable ?? false);
	}

	[Fact]
	public async Task TheCancelOfAnIgnoredLaunch_ThatIsNotAnswered_IsSaidSo()
	{
		using FakeController fake = new() { LaunchReply = """{"job":42,"status":"pending","ignored_fields":{"limit":"web"}}""" };
		fake.Override = static (method, target) => method == "POST" && target.EndsWith("/cancel/", StringComparison.Ordinal) ? string.Empty : null;
		await using ServiceProvider services = fake.Services();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => services.GetRequiredService<IAnsibleSteps>().LaunchJobV1Async(
			new AnsibleLaunchRequestV1 { Connection = "awx", TemplateId = 7, Limit = "web" }, cancellationToken: TestContext.Current.CancellationToken));

		Assert.True(failure.FailureDetails?.IsNonRetriable);
		Assert.Contains("could not be sent or was not answered", failure.Message, StringComparison.Ordinal);
	}

	private sealed class Failing(Exception failure) : IConnectionSource
	{
		public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken) => ValueTask.FromException<ConnectionDefinition?>(failure);
	}
}
