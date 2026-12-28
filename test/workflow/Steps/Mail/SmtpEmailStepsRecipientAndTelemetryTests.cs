// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------


using GoldBull.Workflow.Steps.Mail.Internal;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Proves <see cref="SmtpEmailSteps"/> names each recipient once and counts the sends that fail, against a real loopback
/// listener speaking just enough SMTP.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SmtpEmailStepsRecipientAndTelemetryTests
{
	/// <summary>Verifies that an address listed twice in <c>To</c>, in different case, is one recipient.</summary>
	[Fact]
	public async Task SendEmailV1Async_WithTheSameAddressTwiceInTo_NamesItOnce()
	{
		SmtpTestServer server = new();
		try
		{
			using CountingMeterFactory meters = new();
			SmtpEmailSteps steps = Steps(server, meters);
			EmailNotificationDataV1 request = new("sender@example.com", ["Recipient@Example.com", "recipient@example.com", "other@example.com"], "Subject", "Body");

			await steps.SendEmailV1Async(request, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

			Assert.Equal(["RCPT TO:<Recipient@Example.com>", "RCPT TO:<other@example.com>"], server.RecipientCommands);
			Assert.Equal(1, meters.Total("step.send_email.runs"));
			Assert.Equal(0, meters.Total("step.send_email.failures"));
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(true);
		}
	}

	/// <summary>Verifies that a send the server rejects is counted once as a failure.</summary>
	[Fact]
	public async Task SendEmailV1Async_RejectedByTheServer_CountsOneFailure()
	{
		SmtpTestServer server = new(rejectRecipients: true);
		try
		{
			using CountingMeterFactory meters = new();
			SmtpEmailSteps steps = Steps(server, meters);

			await Assert.ThrowsAsync<StepFailureException>(() => steps.SendEmailV1Async(Request(), cancellationToken: TestContext.Current.CancellationToken)).ConfigureAwait(true);

			Assert.Equal(1, meters.Total("step.send_email.failures"));
			Assert.Equal(0, meters.Total("step.send_email.active"));
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(true);
		}
	}

	/// <summary>Verifies that version 2 counts its attempts and failures on the instruments of version 1.</summary>
	/// <param name="rejectRecipients">Whether the server refuses the send.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendEmailV2Async_Sent_IsCountedOnceWithItsOutcome(bool rejectRecipients)
	{
		SmtpTestServer server = new(rejectRecipients);
		try
		{
			using CountingMeterFactory meters = new();
			SmtpEmailSteps steps = Steps(server, meters);
			EmailNotificationDataV2 request = new("sender@example.com", ["recipient@example.com"], "Subject", "Body");

			Exception? thrown = await Record.ExceptionAsync(
				() => steps.SendEmailV2Async(request, cancellationToken: TestContext.Current.CancellationToken)).ConfigureAwait(true);

			Assert.Equal(rejectRecipients, thrown is StepFailureException);
			Assert.Equal(1, meters.Total("step.send_email.runs"));
			Assert.Equal(rejectRecipients ? 1 : 0, meters.Total("step.send_email.failures"));
			Assert.Equal(0, meters.Total("step.send_email.active"));
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(true);
		}
	}

	/// <summary>Verifies that a cancellation through the token of the step is not a failure.</summary>
	[Fact]
	public async Task SendEmailV1Async_CanceledByTheCaller_CountsNoFailure()
	{
		SmtpTestServer server = new(silent: true);
		try
		{
			using CountingMeterFactory meters = new();
			SmtpEmailSteps steps = Steps(server, meters);
			using CancellationTokenSource caller = new();

			Task send = steps.SendEmailV1Async(Request(), cancellationToken: caller.Token);
			await caller.CancelAsync().ConfigureAwait(true);

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send).ConfigureAwait(true);
			Assert.Equal(0, meters.Total("step.send_email.failures"));
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(true);
		}
	}

	private static SmtpEmailSteps Steps(SmtpTestServer server, CountingMeterFactory meters)
		=> new(new SmtpSettings { Host = "127.0.0.1", Port = server.Port }, logger: null, meters);

	private static EmailNotificationDataV1 Request() => new("sender@example.com", ["recipient@example.com"], "Subject", "Body");
}
