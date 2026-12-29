// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Sockets;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>
/// An IMAP server on the loopback interface that answers as a test says, without TLS. It stands for a server that lies, echoes or never stops; the
/// behaviour of a real server is covered by the container tests.
/// </summary>
/// <remarks>The replies it gives by itself follow the response forms of RFC 3501.</remarks>
internal sealed class FakeImapServer : IAsyncDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly ConcurrentBag<Task> _sessions = [];
	private readonly Task _accepting;
	private long _bytesSent;
	private int _connections;

	public FakeImapServer()
	{
		_listener.Start();
		Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
		_accepting = AcceptAsync();
	}

	public int Port { get; }

	public string Greeting { get; set; } = "* OK [CAPABILITY IMAP4rev1 AUTH=PLAIN] ready";

	public string Capabilities { get; set; } = "IMAP4rev1 AUTH=PLAIN";

	public uint UidValidity { get; set; } = 7;

	/// <summary>Gets or sets whether a folder that is selected for changes opens read-only.</summary>
	public bool ReadOnly { get; set; }

	/// <summary>Gets or sets what answers a command instead of the server; it returns <see langword="false"/> to leave the command to the server.</summary>
	public Func<Command, Task<bool>>? Handle { get; set; }

	/// <summary>Gets every line the clients sent, the answers to a sign-in challenge included.</summary>
	public ConcurrentQueue<string> Lines { get; } = new();

	public string Received => string.Join('\n', Lines);

	public int Connections => Volatile.Read(ref _connections);

	public long BytesSent => Interlocked.Read(ref _bytesSent);

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync().ConfigureAwait(false);
		_listener.Stop();
		await _accepting.ConfigureAwait(false);
		await Task.WhenAll(_sessions).ConfigureAwait(false);
		_listener.Dispose();
		_stop.Dispose();
	}

	private async Task AcceptAsync()
	{
		try
		{
			while (!_stop.IsCancellationRequested)
			{
				TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
				_ = Interlocked.Increment(ref _connections);
				_sessions.Add(ServeAsync(client));
			}
		}
		catch (Exception exception) when (exception is OperationCanceledException or SocketException)
		{
			// The server is being disposed
		}
	}

	private async Task ServeAsync(TcpClient client)
	{
		using (client)
		{
			try
			{
				NetworkStream stream = client.GetStream();
				using StreamReader reader = new(stream, Encoding.UTF8, leaveOpen: true);

				async Task WriteAsync(string text)
				{
					byte[] bytes = Encoding.UTF8.GetBytes(text);
					await stream.WriteAsync(bytes, _stop.Token).ConfigureAwait(false);
					_ = Interlocked.Add(ref _bytesSent, bytes.Length);
				}

				async Task<string?> ReadLineAsync()
				{
					string? line = await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false);
					if (line is not null)
					{
						Lines.Enqueue(line);
					}

					return line;
				}

				await WriteAsync(Greeting + "\r\n").ConfigureAwait(false);
				while (await ReadLineAsync().ConfigureAwait(false) is { } line)
				{
					string[] parts = line.Split(' ');
					if (parts.Length < 2)
					{
						continue;
					}

					string name = parts[1].Equals("UID", StringComparison.OrdinalIgnoreCase) && parts.Length > 2 ? parts[2] : parts[1];
					Command command = new(name.ToUpperInvariant(), parts[0], line, WriteAsync, ReadLineAsync);
					if (Handle is not null && await Handle(command).ConfigureAwait(false))
					{
						continue;
					}

					await AnswerAsync(command).ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
			{
				// The client went away, which is what several tests ask of it
			}
		}
	}

	private async Task AnswerAsync(Command command)
	{
		string status = "OK done";
		switch (command.Name)
		{
			case "CAPABILITY":
				await command.WriteAsync($"* CAPABILITY {Capabilities}\r\n").ConfigureAwait(false);
				break;
			case "AUTHENTICATE":
				await command.WriteAsync("+ \r\n").ConfigureAwait(false);
				_ = await command.ReadLineAsync().ConfigureAwait(false);
				break;
			case "LIST":
				string listed = command.Line.EndsWith("\"\"", StringComparison.Ordinal) ? "(\\Noselect) \"/\" \"\""
					: command.Line.Contains("Archive", StringComparison.Ordinal) ? "() \"/\" \"Archive\""
					: "() \"/\" \"INBOX\"";
				await command.WriteAsync($"* LIST {listed}\r\n").ConfigureAwait(false);
				break;
			case "EXAMINE" or "SELECT":
				await command.WriteAsync($"* 1 EXISTS\r\n* OK [UIDVALIDITY {UidValidity}] valid\r\n").ConfigureAwait(false);
				status = command.Name == "EXAMINE" || ReadOnly ? "OK [READ-ONLY] done" : "OK [READ-WRITE] done";
				break;
			case "SEARCH":
				await command.WriteAsync("* SEARCH 3 4\r\n").ConfigureAwait(false);
				break;
			case "LOGOUT":
				await command.WriteAsync("* BYE\r\n").ConfigureAwait(false);
				break;
			default:
				break;
		}

		await command.WriteAsync($"{command.Tag} {status}\r\n").ConfigureAwait(false);
	}

	/// <summary>A command of a client, with the connection to answer it on.</summary>
	internal sealed record Command(string Name, string Tag, string Line, Func<string, Task> WriteAsync, Func<Task<string?>> ReadLineAsync);
}
