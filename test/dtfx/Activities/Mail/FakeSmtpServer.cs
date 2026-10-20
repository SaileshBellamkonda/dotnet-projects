// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// A real <see cref="TcpListener"/> on the loopback interface that speaks just enough SMTP for <see cref="SmtpClient"/> to complete a plain, unauthenticated send, and records what it receives.
/// </summary>
/// <remarks>
/// <see cref="SmtpClient"/> is not behind an interface the activities could be given a double of, so the test seam is the host and port in <see cref="SmtpSettings"/>: no packet leaves the machine.
/// The server serves one connection, which is all a single send opens.
/// </remarks>
internal sealed class FakeSmtpServer : IAsyncDisposable
{
	private static readonly TimeSpan _receiveTimeout = TimeSpan.FromSeconds(30);

	private static readonly Lock _closedPortsGate = new();

	private static readonly List<Socket> _closedPorts = [];

	private readonly TcpListener _listener;
	private readonly CancellationTokenSource _stopSource = new();
	private readonly TaskCompletionSource<ReceivedMail> _received = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly List<string> _commands = [];
	private readonly List<string> _dataLines = [];
	private readonly Task _session;

	private FakeSmtpServer(TcpListener listener)
	{
		_listener = listener;
		_session = RunSessionAsync(_stopSource.Token);
	}

	/// <summary>Gets the port the server listens on.</summary>
	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	/// <summary>
	/// Starts listening on an operating-system assigned loopback port.
	/// </summary>
	/// <returns>The running server.</returns>
	public static FakeSmtpServer Start()
	{
		TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return new FakeSmtpServer(listener);
	}

	/// <summary>
	/// Finds a loopback port nothing listens on and nothing can take, so a connection to it is refused at once for as long as the test process runs.
	/// </summary>
	/// <remarks>
	/// A port that was bound and released is handed out again to the next listener of the process (to <see cref="Start"/> among others), and a connection to it then reaches that listener. So the port is not released: a socket that is bound to it
	/// and never listens stays for the life of the process. .NET sets address reuse while it binds, which would let a second listener share the port, so the option is turned off after the bind. The test library ContainerLab.Testing holds ports the
	/// same way (<c>ClosedPorts</c>); this project does not reference it, so the few lines are here.
	/// </remarks>
	/// <returns>The port number.</returns>
	/// <exception cref="SocketException">The operating system could not bind a socket.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The socket is held for the life of the process on purpose.")]
	public static int ReserveClosedPort()
	{
		Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		try
		{
			socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
			socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);
			lock (_closedPortsGate)
			{
				_closedPorts.Add(socket);
			}

			return ((IPEndPoint)socket.LocalEndPoint!).Port;
		}
		catch
		{
			socket.Dispose();
			throw;
		}
	}

	/// <summary>
	/// Waits until a complete message has been received.
	/// </summary>
	/// <param name="cancellationToken">The token that ends the wait.</param>
	/// <returns>The commands and message data the client sent.</returns>
	public Task<ReceivedMail> WaitForMailAsync(CancellationToken cancellationToken)
		=> _received.Task.WaitAsync(_receiveTimeout, cancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _stopSource.CancelAsync().ConfigureAwait(false);
		_listener.Stop();
		try
		{
			await _session.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is SocketException or ObjectDisposedException or OperationCanceledException or IOException)
		{
			// Expected once the listener is stopped while it waits for a connection.
		}
		finally
		{
			_stopSource.Dispose();
		}
	}

	private async Task RunSessionAsync(CancellationToken cancellationToken)
	{
		try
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
						_received.TrySetResult(new ReceivedMail([.. _commands], [.. _dataLines]));
						await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
					}
					else
					{
						// The client doubled a leading dot so that no line of the message reads as the terminating one (RFC 5321, section 4.5.2).
						_dataLines.Add(line.StartsWith('.') ? line[1..] : line);
					}

					continue;
				}

				_commands.Add(line);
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
		finally
		{
			// A session that ends without a complete message releases a waiting test instead of leaving it to time out.
			_received.TrySetCanceled(CancellationToken.None);
		}
	}

	/// <summary>
	/// What the client sent for one message.
	/// </summary>
	/// <param name="Commands">The SMTP command lines in order (<c>EHLO</c>, <c>MAIL FROM</c>, <c>RCPT TO</c>, <c>DATA</c>, ...).</param>
	/// <param name="DataLines">The lines of the message itself, headers first, a blank line, then the body.</param>
	internal sealed record ReceivedMail(IReadOnlyList<string> Commands, IReadOnlyList<string> DataLines)
	{
		/// <summary>Gets the command lines that start with a given verb, for example <c>RCPT TO</c>.</summary>
		/// <param name="verb">The verb including its colon, for example <c>RCPT TO:</c>.</param>
		/// <returns>The matching lines in the order they were sent.</returns>
		public string[] CommandsStartingWith(string verb)
			=> [.. Commands.Where(command => command.StartsWith(verb, StringComparison.OrdinalIgnoreCase))];

		/// <summary>Gets the value of a message header, unfolded.</summary>
		/// <param name="name">The header name.</param>
		/// <returns>The header value, or <see langword="null"/> when the message has no such header.</returns>
		public string? Header(string name)
		{
			string prefix = name + ":";
			for (int index = 0; index < DataLines.Count && DataLines[index].Length > 0; index++)
			{
				if (!DataLines[index].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				StringBuilder value = new(DataLines[index][prefix.Length..].Trim());
				while (index + 1 < DataLines.Count && DataLines[index + 1].Length > 0 && char.IsWhiteSpace(DataLines[index + 1][0]))
				{
					index++;
					value.Append(' ').Append(DataLines[index].Trim());
				}

				return value.ToString();
			}

			return null;
		}

		/// <summary>Gets the message body: everything after the first blank line.</summary>
		public string Body
		{
			get
			{
				int separator = -1;
				for (int index = 0; index < DataLines.Count; index++)
				{
					if (DataLines[index].Length == 0)
					{
						separator = index;
						break;
					}
				}

				return separator < 0 ? string.Empty : string.Join('\n', DataLines.Skip(separator + 1)).TrimEnd();
			}
		}
	}
}
