// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>What an <see cref="SmtpTestServer"/> does once it has accepted a message.</summary>
internal enum SmtpGoodbye
{
	/// <summary>It answers <c>QUIT</c>.</summary>
	Answered,

	/// <summary>It closes the connection before the client says anything more.</summary>
	HangUp,

	/// <summary>It reads <c>QUIT</c> and never answers.</summary>
	Unanswered,
}

/// <summary>
/// An SMTP server on an operating-system assigned loopback port that speaks just enough of RFC 5321 for a client to send
/// plain messages, and records the commands and messages it receives. It offers <c>STARTTLS</c> only when a test asks for it.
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
	private readonly string? _rejectedRecipient;
	private readonly bool _offerStartTls;
	private readonly X509Certificate2? _certificate;
	private readonly SmtpGoodbye _goodbye;
	private readonly IReadOnlyCollection<string>? _acceptedTokens;
	private readonly bool _challengeRefusedToken;
	private readonly bool _hangUpAfterRefusal;
	private readonly Task _acceptLoop;

	/// <summary>Starts listening.</summary>
	/// <param name="rejectRecipients">Whether every <c>RCPT TO</c> is answered with an error.</param>
	/// <param name="silent">Whether a connection is accepted and never greeted.</param>
	/// <param name="offerSignIn">Whether the answer to <c>EHLO</c> offers <c>AUTH</c>.</param>
	/// <param name="greeting">The reply a new connection gets. Anything but a <c>220</c> reply refuses it.</param>
	/// <param name="rejectedRecipient">The one address whose <c>RCPT TO</c> is answered with an error.</param>
	/// <param name="offerStartTls">Whether the answer to <c>EHLO</c> offers <c>STARTTLS</c>. Without a certificate the command is then refused.</param>
	/// <param name="certificate">The certificate of the TLS layer that <c>STARTTLS</c> starts.</param>
	/// <param name="goodbye">What happens once a message is accepted.</param>
	/// <param name="acceptedTokens">The access tokens <c>AUTH XOAUTH2</c> takes. Without them the mechanism is not offered.</param>
	/// <param name="challengeRefusedToken">
	/// Whether a refused token is first answered with a challenge that holds the error, as Gmail and Exchange Online do.
	/// </param>
	/// <param name="hangUpAfterRefusal">Whether the connection is closed once a token is refused.</param>
	public SmtpTestServer(bool rejectRecipients = false, bool silent = false, bool offerSignIn = false, string greeting = "220 smtp.test ready",
		string? rejectedRecipient = null, bool offerStartTls = false, X509Certificate2? certificate = null, SmtpGoodbye goodbye = SmtpGoodbye.Answered,
		IReadOnlyCollection<string>? acceptedTokens = null, bool challengeRefusedToken = false,
		bool hangUpAfterRefusal = false)
	{
		_rejectedRecipient = rejectedRecipient;
		_offerStartTls = offerStartTls;
		_certificate = certificate;
		_goodbye = goodbye;
		_acceptedTokens = acceptedTokens;
		_challengeRefusedToken = challengeRefusedToken;
		_hangUpAfterRefusal = hangUpAfterRefusal;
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
		=> exception is IOException or SocketException or ObjectDisposedException or OperationCanceledException or AuthenticationException;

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

				using NetworkStream stream = client.GetStream();
				if (await ConverseAsync(stream, _greeting, cancellationToken).ConfigureAwait(false))
				{
					using SslStream secured = new(stream, leaveInnerStreamOpen: true);
					await secured.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _certificate }, cancellationToken)
						.ConfigureAwait(false);
					await ConverseAsync(secured, greeting: null, cancellationToken).ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (IsExpectedOnStop(exception))
			{
				// The server was stopped, or the client dropped the connection.
			}
		}
	}

	/// <summary>Speaks SMTP on one transport until the client leaves or asks for TLS.</summary>
	/// <returns>Whether the client is to start TLS next.</returns>
	private async Task<bool> ConverseAsync(Stream transport, string? greeting, CancellationToken cancellationToken)
	{
		using StreamReader reader = new(transport, Encoding.Latin1, leaveOpen: true);
		using StreamWriter writer = new(transport, Encoding.Latin1, leaveOpen: true) { NewLine = "\r\n", AutoFlush = true };
		if (greeting is not null)
		{
			await writer.WriteLineAsync(greeting).ConfigureAwait(false);
		}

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
					if (_goodbye == SmtpGoodbye.HangUp)
					{
						return false;
					}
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
				string signIn = _acceptedTokens is null ? "AUTH PLAIN LOGIN" : "AUTH PLAIN LOGIN XOAUTH2";
				string[] offers = [.. _offerStartTls ? ["STARTTLS"] : Array.Empty<string>(), .. _offerSignIn || _acceptedTokens is not null ? [signIn] : Array.Empty<string>()];
				string[] replies = ["smtp.test", .. offers];
				reply = string.Join("\r\n", replies.Select((text, index) => (index == replies.Length - 1 ? "250 " : "250-") + text));
			}
			else if (line.StartsWith("STARTTLS", StringComparison.OrdinalIgnoreCase))
			{
				if (_certificate is not null)
				{
					await writer.WriteLineAsync("220 Ready to start TLS").ConfigureAwait(false);
					return true;
				}

				reply = "454 TLS not available";
			}
			else if (line.StartsWith("MAIL FROM:", StringComparison.OrdinalIgnoreCase))
			{
				sender = AddressOf(line);
			}
			else if (line.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase))
			{
				if (_rejectRecipients || string.Equals(AddressOf(line), _rejectedRecipient, StringComparison.OrdinalIgnoreCase))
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
			else if (line.StartsWith("AUTH XOAUTH2 ", StringComparison.OrdinalIgnoreCase))
			{
				// "user=name^Aauth=Bearer token^A^A" in Base64
				string response = line["AUTH XOAUTH2 ".Length..];
				string token = Encoding.UTF8.GetString(Convert.FromBase64String(response)).Split("auth=Bearer ")[1].TrimEnd('\u0001');
				reply = "235 OK";
				if (_acceptedTokens?.Contains(token) != true)
				{
					if (_challengeRefusedToken)
					{
						await writer.WriteLineAsync("334 " + Convert.ToBase64String("{\"status\":\"401\"}"u8)).ConfigureAwait(false);
						_commands.Enqueue(await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) ?? string.Empty);
					}

					// Repeats what it was sent, as a careless server might
					reply = $"535 5.7.3 Refused {response} {token}";
					if (_hangUpAfterRefusal)
					{
						await writer.WriteLineAsync(reply).ConfigureAwait(false);
						return false;
					}
				}
			}
			else if (line.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase))
			{
				reply = "235 OK";
			}
			else if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
			{
				if (_goodbye == SmtpGoodbye.Unanswered)
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
				}

				await writer.WriteLineAsync("221 Bye").ConfigureAwait(false);
				return false;
			}

			await writer.WriteLineAsync(reply).ConfigureAwait(false);
		}

		return false;
	}

	private static string AddressOf(string command)
	{
		int open = command.IndexOf('<', StringComparison.Ordinal);
		int close = command.IndexOf('>', StringComparison.Ordinal);
		return open >= 0 && close > open ? command[(open + 1)..close] : string.Empty;
	}
}
