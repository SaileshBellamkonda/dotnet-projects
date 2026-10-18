// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Mail;
using System.Net.Sockets;

using GoldBull.Workflow.Steps.Mail.Internal;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// Proves <see cref="SmtpEmailSteps"/> threads its <see cref="CancellationToken"/> parameter through to
/// <see cref="SmtpClient.SendMailAsync(MailMessage, CancellationToken)"/> and combines it with
/// <see cref="SmtpSettings.SendTimeout"/>, against a minimal real TCP listener speaking just enough SMTP rather
/// than a hand-rolled fake -- <see cref="SmtpClient"/> is not behind an interface this step library could
/// substitute directly.
/// </summary>
public sealed class SmtpEmailStepsCancellationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendEmailV1Async_AgainstAServerThatRespondsPromptly_SendsSuccessfully()
	{
		FakeSmtpServer server = await FakeSmtpServer.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		try
		{
			SmtpEmailSteps steps = new(new SmtpSettings { Host = "127.0.0.1", Port = server.Port }, logger: null, meterFactory: null);

			await steps.SendEmailV1Async(Request(), TestContext.Current.CancellationToken).ConfigureAwait(true);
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
		FakeSmtpServer server = await FakeSmtpServer.StartAsync(TestContext.Current.CancellationToken, respond: false).ConfigureAwait(true);
		try
		{
			SmtpSettings settings = new() { Host = "127.0.0.1", Port = server.Port, SendTimeout = TimeSpan.FromMilliseconds(50) };
			SmtpEmailSteps steps = new(settings, logger: null, meterFactory: null);

			StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
				() => steps.SendEmailV1Async(Request(), TestContext.Current.CancellationToken));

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
		FakeSmtpServer server = await FakeSmtpServer.StartAsync(TestContext.Current.CancellationToken, respond: false).ConfigureAwait(true);
		try
		{
			SmtpEmailSteps steps = new(new SmtpSettings { Host = "127.0.0.1", Port = server.Port }, logger: null, meterFactory: null);
			using CancellationTokenSource caller = new();

			Task sendTask = steps.SendEmailV1Async(Request(), caller.Token);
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

	/// <summary>
	/// A real <see cref="TcpListener"/> speaking just enough SMTP for <see cref="SmtpClient"/> to complete a plain,
	/// unauthenticated send -- or, with <paramref name="respond"/> <see langword="false"/>, accepting the
	/// connection and then never writing anything, so the client sits waiting for a greeting that never comes.
	/// </summary>
	private sealed class FakeSmtpServer : IAsyncDisposable
	{
		private readonly TcpListener _listener;
		private readonly CancellationTokenSource _stopSource;
		private readonly Task _acceptLoop;

		private FakeSmtpServer(TcpListener listener, bool respond, CancellationTokenSource stopSource)
		{
			_listener = listener;
			_stopSource = stopSource;
			_acceptLoop = respond ? RespondAsync(stopSource.Token) : AcceptAndIgnoreAsync(stopSource.Token);
		}

		public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

		/// <summary>Starts listening on an OS-assigned loopback port.</summary>
		/// <remarks>
		/// The accept loop runs against its own linked token, canceled explicitly by <see cref="DisposeAsync"/>
		/// rather than relying on <paramref name="cancellationToken"/> alone -- that token is typically the test's
		/// own <c>TestContext.Current.CancellationToken</c>, which only fires on the test framework's own timeout,
		/// not when this instance is disposed. Without the extra source, <see cref="AcceptAndIgnoreAsync"/>'s
		/// infinite delay would never unblock and disposal would hang.
		/// </remarks>
		public static Task<FakeSmtpServer> StartAsync(CancellationToken cancellationToken, bool respond = true)
		{
			TcpListener listener = new(IPAddress.Loopback, 0);
			listener.Start();
			CancellationTokenSource stopSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			return Task.FromResult(new FakeSmtpServer(listener, respond, stopSource));
		}

		public async ValueTask DisposeAsync()
		{
			await _stopSource.CancelAsync().ConfigureAwait(false);
			_listener.Stop();
			try
			{
				await _acceptLoop.ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is SocketException or ObjectDisposedException or OperationCanceledException)
			{
				// Expected once the listener is stopped mid-accept.
			}
			finally
			{
				_stopSource.Dispose();
			}
		}

		private async Task AcceptAndIgnoreAsync(CancellationToken cancellationToken)
		{
			using TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
		}

		private async Task RespondAsync(CancellationToken cancellationToken)
		{
			using TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
			using NetworkStream stream = client.GetStream();
			using StreamReader reader = new(stream, Encoding.ASCII);
			using StreamWriter writer = new(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };

			await writer.WriteLineAsync("220 fake.smtp ready").ConfigureAwait(false);

			bool inData = false;
			string? line;
			while ((line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false)) is not null)
			{
				if (inData)
				{
					if (line == ".")
					{
						inData = false;
						await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
					}

					continue;
				}

				if (line.StartsWith("DATA", StringComparison.OrdinalIgnoreCase))
				{
					inData = true;
					await writer.WriteLineAsync("354 Send message, end with <CRLF>.<CRLF>").ConfigureAwait(false);
				}
				else if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
				{
					await writer.WriteLineAsync("221 Bye").ConfigureAwait(false);
					return;
				}
				else
				{
					await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
				}
			}
		}
	}
}
