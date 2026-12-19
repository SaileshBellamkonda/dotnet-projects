// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what the sends publish on the OpsRotaPlus meter and activity source, and that no recipient or secret is in it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handlers and clients of a test live as long as the test.")]
public sealed class SmtpTelemetryTests
{
	private const string RECIPIENT = "jsmith@example.com";

	[Fact]
	public async Task AnAcceptedMessage_IsCountedAsSent()
	{
		using LoopbackSmtpServer server = new();
		using NotificationTelemetryRecorder telemetry = new();

		Assert.True(await CreateService(server.Port).SendEmailAsync(RECIPIENT, "subject", "body", TestContext.Current.CancellationToken).ConfigureAwait(true));

		telemetry.AssertSent("email", "smtp");
		telemetry.AssertNoSecret(RECIPIENT);
	}

	[Fact]
	public async Task ARefusedConnection_IsCountedAsAFailure()
	{
		using NotificationTelemetryRecorder telemetry = new();

		await Assert.ThrowsAnyAsync<Exception>(
			() => CreateService(ClosedPort()).SendEmailAsync(RECIPIENT, "subject", "body", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		telemetry.AssertFailed("email", "smtp", "other");
		telemetry.AssertNoSecret(RECIPIENT);
	}

	private static int ClosedPort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();

		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	private static OpsRotaPlusEmailNotificationService CreateService(int port)
		=> new(new OpsRotaPlusSmtpOptions { Host = "127.0.0.1", Port = port, UseSsl = false, FromAddress = "notifications@example.invalid" }, logger: null);

	[Fact]
	public async Task AValueOutsideTheSets_IsRecordedAsOther()
	{
		using NotificationTelemetryRecorder telemetry = new();

		await OpsRotaPlusTelemetry.MeasureAsync("jsmith@example.com", "+15551234567", static () => Task.FromResult(true), static sent => sent).ConfigureAwait(true);

		telemetry.AssertSent("other", "other");
	}

	/// <summary>Accepts one message over SMTP on a loopback port.</summary>
	private sealed class LoopbackSmtpServer : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		public LoopbackSmtpServer()
		{
			_listener.Start();
			Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
			_ = ServeAsync();
		}

		public int Port { get; }

		public void Dispose() => _listener.Dispose();

		private async Task ServeAsync()
		{
			using TcpClient client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
			using NetworkStream stream = client.GetStream();
			using StreamReader reader = new(stream);
			using StreamWriter writer = new(stream) { NewLine = "\r\n", AutoFlush = true };
			await writer.WriteLineAsync("220 loopback").ConfigureAwait(false);
			bool data = false;

			while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
			{
				if (data)
				{
					if (line != ".")
					{
						continue;
					}

					data = false;
					await writer.WriteLineAsync("250 accepted").ConfigureAwait(false);
				}
				else if (line.StartsWith("DATA", StringComparison.OrdinalIgnoreCase))
				{
					data = true;
					await writer.WriteLineAsync("354 go on").ConfigureAwait(false);
				}
				else if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
				{
					await writer.WriteLineAsync("221 bye").ConfigureAwait(false);
					return;
				}
				else
				{
					await writer.WriteLineAsync("250 ok").ConfigureAwait(false);
				}
			}
		}
	}
}
