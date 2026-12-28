// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Sockets;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// An SMTP server on an operating-system assigned loopback port that speaks just enough of RFC 5321 for a client to send
/// plain messages, and records the commands and messages it receives. It never offers <c>STARTTLS</c>.
/// </summary>
internal sealed class SmtpTestServer : IAsyncDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stopSource = new();
	private readonly ConcurrentQueue<string> _commands = new();
	private readonly ConcurrentQueue<SmtpTestMessage> _messages = new();
	private readonly ConcurrentQueue<int> _clientPorts = new();
	private readonly ConcurrentQueue<Task> _sessions = new();
	private readonly bool _rejectRecipients;
	private readonly bool _silent;
	private readonly bool _offerSignIn;
	private readonly string _greeting;
	private readonly Task _acceptLoop;

	/// <summary>Starts listening.</summary>
	/// <param name="rejectRecipients">Whether every <c>RCPT TO</c> is answered with an error.</param>
	/// <param name="silent">Whether a connection is accepted and never greeted.</param>
	/// <param name="offerSignIn">Whether the answer to <c>EHLO</c> offers <c>AUTH</c>.</param>
	/// <param name="greeting">The reply a new connection gets. Anything but a <c>220</c> reply refuses it.</param>
	public SmtpTestServer(bool rejectRecipients = false, bool silent = false, bool offerSignIn = false, string greeting = "220 smtp.test ready")
	{
		_rejectRecipients = rejectRecipients;
		_silent = silent;
		_offerSignIn = offerSignIn;
		_greeting = greeting;
		_listener.Start();
		_acceptLoop = AcceptAsync(_stopSource.Token);
	}

	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	/// <summary>Gets every command line received, over all connections, in the order of arrival.</summary>
	public string[] Commands => [.. _commands];

	/// <summary>Gets the <c>RCPT TO</c> command lines.</summary>
	public string[] RecipientCommands => [.. _commands.Where(static command => command.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase))];

	/// <summary>Gets the messages whose data was received completely.</summary>
	public SmtpTestMessage[] Messages => [.. _messages];

	/// <summary>Counts the connections made so far. Call it once, after the client is done.</summary>
	/// <remarks>
	/// The listener hands connections out in the order they arrived. So once a probe made here is accepted, every earlier
	/// connection is recorded, and a count of zero cannot come from an accept that is still pending.
	/// </remarks>
	public async Task<int> CountConnectionsAsync(CancellationToken cancellationToken)
	{
		using TcpClient probe = new();
		await probe.ConnectAsync(IPAddress.Loopback, Port, cancellationToken).ConfigureAwait(false);
		int probePort = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
		while (true)
		{
			int index = Array.IndexOf([.. _clientPorts], probePort);
			if (index >= 0)
			{
				return index;
			}

			await Task.Delay(10, cancellationToken).ConfigureAwait(false);
		}
	}

	public async ValueTask DisposeAsync()
	{
		await _stopSource.CancelAsync().ConfigureAwait(false);
		_listener.Dispose();
		try
		{
			await _acceptLoop.ConfigureAwait(false);
		}
		catch (Exception exception) when (IsExpectedOnStop(exception))
		{
			// The listener was stopped while it waited for a connection.
		}

		await Task.WhenAll(_sessions).ConfigureAwait(false);
		_stopSource.Dispose();
	}

	private static bool IsExpectedOnStop(Exception exception)
		=> exception is IOException or SocketException or ObjectDisposedException or OperationCanceledException;

	private async Task AcceptAsync(CancellationToken cancellationToken)
	{
		while (!cancellationToken.IsCancellationRequested)
		{
			TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
			_clientPorts.Enqueue(((IPEndPoint)client.Client.RemoteEndPoint!).Port);
			_sessions.Enqueue(ServeAsync(client, cancellationToken));
		}
	}

	private async Task ServeAsync(TcpClient client, CancellationToken cancellationToken)
	{
		using (client)
		{
			try
			{
				if (_silent)
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
				}

				await ConverseAsync(client, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (IsExpectedOnStop(exception))
			{
				// The server was stopped, or the client dropped the connection.
			}
		}
	}

	private async Task ConverseAsync(TcpClient client, CancellationToken cancellationToken)
	{
		using NetworkStream stream = client.GetStream();
		using StreamReader reader = new(stream, Encoding.Latin1);
		using StreamWriter writer = new(stream, Encoding.Latin1) { NewLine = "\r\n", AutoFlush = true };
		await writer.WriteLineAsync(_greeting).ConfigureAwait(false);

		string sender = string.Empty;
		List<string> recipients = [];
		List<string>? data = null;
		while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
		{
			if (data is not null)
			{
				if (line == ".")
				{
					_messages.Enqueue(new SmtpTestMessage(sender, [.. recipients], data));
					data = null;
					recipients.Clear();
					await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
				}
				else
				{
					// The client doubles a leading dot (RFC 5321, section 4.5.2).
					data.Add(line.StartsWith('.') ? line[1..] : line);
				}

				continue;
			}

			_commands.Enqueue(line);
			string reply = "250 OK";
			if (line.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase))
			{
				reply = _offerSignIn ? "250-smtp.test\r\n250 AUTH PLAIN LOGIN" : "250 smtp.test";
			}
			else if (line.StartsWith("MAIL FROM:", StringComparison.OrdinalIgnoreCase))
			{
				sender = AddressOf(line);
			}
			else if (line.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase))
			{
				if (_rejectRecipients)
				{
					reply = "550 No such user";
				}
				else
				{
					recipients.Add(AddressOf(line));
				}
			}
			else if (line.StartsWith("DATA", StringComparison.OrdinalIgnoreCase))
			{
				data = [];
				reply = "354 End with <CRLF>.<CRLF>";
			}
			else if (line.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase))
			{
				reply = "235 OK";
			}
			else if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
			{
				await writer.WriteLineAsync("221 Bye").ConfigureAwait(false);
				return;
			}

			await writer.WriteLineAsync(reply).ConfigureAwait(false);
		}
	}

	private static string AddressOf(string command)
	{
		int open = command.IndexOf('<', StringComparison.Ordinal);
		int close = command.IndexOf('>', StringComparison.Ordinal);
		return open >= 0 && close > open ? command[(open + 1)..close] : string.Empty;
	}
}
