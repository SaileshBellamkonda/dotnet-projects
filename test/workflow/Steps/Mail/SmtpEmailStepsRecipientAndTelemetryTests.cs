// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Sockets;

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
		RecordingSmtpServer server = new();
		try
		{
			using CountingMeterFactory meters = new();
			SmtpEmailSteps steps = Steps(server, meters);
			EmailNotificationDataV1 request = new("sender@example.com", ["Recipient@Example.com", "recipient@example.com", "other@example.com"], "Subject", "Body");

			await steps.SendEmailV1Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

			Assert.Equal(["RCPT TO:<Recipient@Example.com>", "RCPT TO:<other@example.com>"], server.Recipients);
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
		RecordingSmtpServer server = new(rejectRecipients: true);
		try
		{
			using CountingMeterFactory meters = new();
			SmtpEmailSteps steps = Steps(server, meters);

			await Assert.ThrowsAsync<StepFailureException>(() => steps.SendEmailV1Async(Request(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

			Assert.Equal(1, meters.Total("step.send_email.failures"));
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
		RecordingSmtpServer server = new(silent: true);
		try
		{
			using CountingMeterFactory meters = new();
			SmtpEmailSteps steps = Steps(server, meters);
			using CancellationTokenSource caller = new();

			Task send = steps.SendEmailV1Async(Request(), caller.Token);
			await caller.CancelAsync().ConfigureAwait(true);

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send).ConfigureAwait(true);
			Assert.Equal(0, meters.Total("step.send_email.failures"));
		}
		finally
		{
			await server.DisposeAsync().ConfigureAwait(true);
		}
	}

	private static SmtpEmailSteps Steps(RecordingSmtpServer server, CountingMeterFactory meters)
		=> new(new SmtpSettings { Host = "127.0.0.1", Port = server.Port }, logger: null, meters);

	private static EmailNotificationDataV1 Request() => new("sender@example.com", ["recipient@example.com"], "Subject", "Body");

	/// <summary>Sums what the instruments of the meters it creates record, and no other meter's.</summary>
	private sealed class CountingMeterFactory : IMeterFactory
	{
		private readonly ConcurrentDictionary<string, long> _totals = new(StringComparer.Ordinal);
		private readonly List<Meter> _meters = [];
		private readonly MeterListener _listener = new();

		public CountingMeterFactory()
		{
			_listener.InstrumentPublished = (instrument, listener) =>
			{
				if (ReferenceEquals(instrument.Meter.Scope, this))
				{
					listener.EnableMeasurementEvents(instrument);
				}
			};
			_listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => _totals.AddOrUpdate(instrument.Name, value, (_, total) => total + value));
			_listener.Start();
		}

		public long Total(string instrument) => _totals.GetValueOrDefault(instrument);

		public Meter Create(MeterOptions options)
		{
			Meter meter = new(options.Name, options.Version, options.Tags, scope: this);
			_meters.Add(meter);
			return meter;
		}

		public void Dispose()
		{
			_listener.Dispose();
			foreach (Meter meter in _meters)
			{
				meter.Dispose();
			}
		}
	}

	/// <summary>
	/// Serves one connection on an operating-system assigned loopback port and keeps the recipient commands it receives. A
	/// silent server accepts the connection and never greets.
	/// </summary>
	private sealed class RecordingSmtpServer : IAsyncDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
		private readonly CancellationTokenSource _stopSource = new();
		private readonly ConcurrentQueue<string> _recipients = new();
		private readonly Task _session;

		public RecordingSmtpServer(bool rejectRecipients = false, bool silent = false)
		{
			_listener.Start();
			_session = RunAsync(rejectRecipients, silent, _stopSource.Token);
		}

		public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

		public string[] Recipients => [.. _recipients];

		public async ValueTask DisposeAsync()
		{
			await _stopSource.CancelAsync().ConfigureAwait(false);
			_listener.Dispose();
			try
			{
				await _session.ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
			{
				// Expected when the server is stopped mid-accept or the client drops the connection.
			}
			finally
			{
				_stopSource.Dispose();
			}
		}

		private async Task RunAsync(bool rejectRecipients, bool silent, CancellationToken cancellationToken)
		{
			using TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
			if (silent)
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}

			using NetworkStream stream = client.GetStream();
			using StreamReader reader = new(stream, Encoding.ASCII);
			using StreamWriter writer = new(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
			await writer.WriteLineAsync("220 fake.smtp ready").ConfigureAwait(false);

			bool inData = false;
			while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
			{
				if (inData)
				{
					if (line == ".")
					{
						inData = false;
						await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
					}
				}
				else if (line.StartsWith("DATA", StringComparison.OrdinalIgnoreCase))
				{
					inData = true;
					await writer.WriteLineAsync("354 End with <CRLF>.<CRLF>").ConfigureAwait(false);
				}
				else if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
				{
					await writer.WriteLineAsync("221 Bye").ConfigureAwait(false);
					return;
				}
				else if (line.StartsWith("RCPT", StringComparison.OrdinalIgnoreCase))
				{
					_recipients.Enqueue(line);
					await writer.WriteLineAsync(rejectRecipients ? "550 No such user" : "250 OK").ConfigureAwait(false);
				}
				else
				{
					await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
				}
			}
		}
	}
}
