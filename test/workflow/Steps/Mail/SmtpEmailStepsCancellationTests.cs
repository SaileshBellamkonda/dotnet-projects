// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Mail;

using GoldBull.Workflow.Steps.Mail.Internal;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Proves <see cref="SmtpEmailSteps"/> threads its <see cref="CancellationToken"/> parameter through to
/// <see cref="SmtpClient.SendMailAsync(MailMessage, CancellationToken)"/> and combines it with
/// <see cref="SmtpSettings.SendTimeout"/>, against <see cref="SmtpTestServer"/> on the loopback interface, since
/// <see cref="SmtpClient"/> is not behind an interface this step library could substitute.
/// </summary>
public sealed class SmtpEmailStepsCancellationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailV1Async_AgainstAServerThatRespondsPromptly_SendsSuccessfully()
	{
		SmtpTestServer server = new();
		try
		{
			SmtpEmailSteps steps = new(new SmtpSettings { Host = "127.0.0.1", Port = server.Port }, logger: null, meterFactory: null);

			await steps.SendEmailV1Async(Request(), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(true);
		}
	}

	/// <summary>A server that never greets ties up the send forever unless <see cref="SmtpSettings.SendTimeout"/> ends it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailV1Async_WithASendTimeoutAgainstAnUnresponsiveServer_ThrowsStepFailureExceptionWrappingOperationCanceled()
	{
		SmtpTestServer server = new(silent: true);
		try
		{
			SmtpSettings settings = new() { Host = "127.0.0.1", Port = server.Port, SendTimeout = TimeSpan.FromMilliseconds(50) };
			SmtpEmailSteps steps = new(settings, logger: null, meterFactory: null);

			StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
				() => steps.SendEmailV1Async(Request(), cancellationToken: TestContext.Current.CancellationToken));

			Assert.IsAssignableFrom<OperationCanceledException>(thrown.InnerException);
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(true);
		}
	}

	/// <summary>
	/// The caller's own token still ends the send even with no <see cref="SmtpSettings.SendTimeout"/> configured,
	/// and the cancellation surfaces as itself rather than as a step failure so the dispatcher can tell an abort from a failure.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailV1Async_WithNoSendTimeout_TheCallersOwnTokenCancelsTheSendAsOperationCanceled()
	{
		SmtpTestServer server = new(silent: true);
		try
		{
			SmtpEmailSteps steps = new(new SmtpSettings { Host = "127.0.0.1", Port = server.Port }, logger: null, meterFactory: null);
			using CancellationTokenSource caller = new();

			Task sendTask = steps.SendEmailV1Async(Request(), cancellationToken: caller.Token);
			await caller.CancelAsync().ConfigureAwait(true);

			OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sendTask);
			Assert.IsNotType<StepFailureException>(thrown);
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(true);
		}
	}

	private static EmailNotificationDataV1 Request() => new("sender@example.com", ["recipient@example.com"], "Subject", "Body");
}
