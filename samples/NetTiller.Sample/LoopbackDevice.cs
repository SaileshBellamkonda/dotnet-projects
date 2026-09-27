// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The device behind the sample transport: an in-memory command line interface that a test scripts, reached over a loopback "wire" with no socket.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two faces.</b> A device made with a prompt (the default) is a shell: it prints the prompt when a connection is made, answers every line with the line itself (like a terminal that echoes), the output
/// scripted for it with <see cref="Respond"/> or <see cref="UNKNOWN_COMMAND_OUTPUT"/>, and the prompt again, and ends the connection on <see cref="LOGOUT_COMMAND"/>. A device made with a <see langword="null"/> prompt is a
/// raw wire: it prints nothing and answers nothing of its own, and what it sends is what the test sends with <see cref="Send(string)"/>, which is what the transport contract of the test library needs.
/// </para>
/// <para>
/// <b>The wire.</b> <see cref="Send(string)"/>, <see cref="Close"/>, <see cref="Drop"/> and <see cref="StopReading"/> act as the device end of the most recent connection does, whatever the device is: they send bytes, end the
/// connection in an orderly way or abruptly, and stop taking what the transport writes. Everything the transport wrote is recorded in <see cref="Received"/>, and every complete line of it, for a shell, in
/// <see cref="Commands"/>.
/// </para>
/// <para>
/// The device is safe to use from several threads. It talks in the encoding of the request that opened the connection (UTF-8 unless the host says otherwise). Connections are not limited: every connection to the device has
/// a wire of its own, and the members above act on the latest.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class LoopbackDevice
{
	/// <summary>The prompt of a device that is not given one.</summary>
	public const string DEFAULT_PROMPT = "loopback> ";

	/// <summary>The command that logs the user out: the device answers it with <c>logout</c> and ends the connection.</summary>
	public const string LOGOUT_COMMAND = "exit";

	/// <summary>The output of a command that nobody scripted.</summary>
	public const string UNKNOWN_COMMAND_OUTPUT = "% Unknown command.";

	/// <summary>The number of writes a device that stopped reading (<see cref="StopReading"/>) holds unread; the next write of the transport waits until the device reads again or the transport lets go.</summary>
	public const int WINDOW_WRITES = 4;

	/// <summary>The message of the exception that a member of the wire throws while no connection was ever made.</summary>
	public const string NO_CONNECTION_MESSAGE = "No connection has been made to this device yet.";

	/// <summary>The message of the exception that the constructor throws for a prompt it cannot work with.</summary>
	public const string INVALID_PROMPT_MESSAGE = "A prompt is one line that ends with #, >, $ or %, followed by blanks at most.";

	/// <summary>The message of the exception that <see cref="Respond"/> throws for a command it cannot script.</summary>
	public const string INVALID_COMMAND_MESSAGE = "A scripted command is one non-blank line.";

	private static readonly char[] _promptTerminators = ['#', '>', '$', '%'];

	private readonly Lock _sync = new();

	private readonly Dictionary<string, string> _responses = new(StringComparer.Ordinal);

	private readonly List<string> _commands = [];

	private readonly StringBuilder _received = new();

	private LoopbackConnection? _current;

	private int _connections;

	private int _open;

	/// <summary>Initializes a new instance of the <see cref="LoopbackDevice"/> class.</summary>
	/// <param name="prompt">The prompt of the shell, or <see langword="null"/> for a raw wire that prints and answers nothing of its own.</param>
	/// <exception cref="ArgumentException"><paramref name="prompt"/> is not one line that ends with <c>#</c>, <c>&gt;</c>, <c>$</c> or <c>%</c> followed by blanks at most; the message is fixed and never quotes it.</exception>
	public LoopbackDevice(string? prompt = DEFAULT_PROMPT)
	{
		if (prompt is not null && !IsValidPrompt(prompt))
		{
			throw new ArgumentException(INVALID_PROMPT_MESSAGE, nameof(prompt));
		}

		Prompt = prompt;
	}

	/// <summary>Gets the prompt of the shell.</summary>
	/// <value>The prompt, or <see langword="null"/> for a raw wire.</value>
	public string? Prompt { get; }

	/// <summary>Gets the number of connections that were ever made to the device.</summary>
	/// <value>Zero until a client connects.</value>
	public int Connections
	{
		get
		{
			lock (_sync)
			{
				return _connections;
			}
		}
	}

	/// <summary>Gets the number of connections whose client side has not let go yet.</summary>
	/// <value>Zero when every session that was opened to the device has been closed.</value>
	public int OpenConnections
	{
		get
		{
			lock (_sync)
			{
				return _open;
			}
		}
	}

	/// <summary>Gets every line the shell received, in order, without its line ending.</summary>
	/// <value>A snapshot; empty for a raw wire and until a client writes a complete line.</value>
	public IReadOnlyList<string> Commands
	{
		get
		{
			lock (_sync)
			{
				return [.. _commands];
			}
		}
	}

	/// <summary>Gets everything the clients wrote to the device, as text.</summary>
	/// <value>A snapshot, in the order the device took it.</value>
	public string Received
	{
		get
		{
			lock (_sync)
			{
				return _received.ToString();
			}
		}
	}

	/// <summary>Scripts the output of a command.</summary>
	/// <param name="command">The command, compared exactly.</param>
	/// <param name="output">The output; its line endings are replaced by the ones a terminal uses. Empty for a command that prints nothing.</param>
	/// <returns>The same device, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="command"/> is not one non-blank line, or is <see cref="LOGOUT_COMMAND"/>, which the device answers by itself; the message is fixed and never quotes it.</exception>
	public LoopbackDevice Respond(string command, string output)
	{
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(output);

		if (string.IsNullOrWhiteSpace(command) || command.Contains('\n', StringComparison.Ordinal) || command.Contains('\r', StringComparison.Ordinal) || string.Equals(command, LOGOUT_COMMAND, StringComparison.Ordinal))
		{
			throw new ArgumentException(INVALID_COMMAND_MESSAGE, nameof(command));
		}

		string terminal = output.Length == 0 ? string.Empty : output.TrimEnd('\r', '\n').ReplaceLineEndings("\r\n") + "\r\n";
		lock (_sync)
		{
			_responses[command] = terminal;
		}

		return this;
	}

	/// <summary>Sends text to the latest connection, as the device would.</summary>
	/// <param name="text">The text, delivered as one chunk.</param>
	/// <returns><see langword="true"/> when the chunk was queued; <see langword="false"/> when the connection has ended and the text was dropped.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">No connection was ever made (<see cref="NO_CONNECTION_MESSAGE"/>).</exception>
	public bool Send(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return Latest().Send(text);
	}

	/// <summary>Sends bytes to the latest connection, as the device would.</summary>
	/// <param name="bytes">The bytes, delivered as one chunk; a part of a character is allowed, the transport reassembles it.</param>
	/// <returns><see langword="true"/> when the chunk was queued; <see langword="false"/> when the connection has ended and the bytes were dropped.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="bytes"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">No connection was ever made (<see cref="NO_CONNECTION_MESSAGE"/>).</exception>
	public bool Send(byte[] bytes)
	{
		ArgumentNullException.ThrowIfNull(bytes);

		return Latest().Send(bytes);
	}

	/// <summary>Ends the latest connection the way a device does when the user logs out: what was sent before can still be read, then the connection ends.</summary>
	/// <exception cref="InvalidOperationException">No connection was ever made (<see cref="NO_CONNECTION_MESSAGE"/>).</exception>
	public void Close() => Latest().Close();

	/// <summary>Ends the latest connection the way a crashed device or a dropped network does: the transport sees the read fail.</summary>
	/// <exception cref="InvalidOperationException">No connection was ever made (<see cref="NO_CONNECTION_MESSAGE"/>).</exception>
	public void Drop() => Latest().Drop();

	/// <summary>Makes the device stop taking what the latest connection writes, so that after <see cref="WINDOW_WRITES"/> writes the next one waits.</summary>
	/// <exception cref="InvalidOperationException">No connection was ever made (<see cref="NO_CONNECTION_MESSAGE"/>).</exception>
	public void StopReading() => Latest().StopReading();

	/// <summary>Makes a connection, as the factory of the transport does.</summary>
	/// <param name="encoding">The encoding of the request.</param>
	/// <returns>The connection, which already holds the prompt of a shell.</returns>
	internal LoopbackConnection Connect(Encoding encoding)
	{
		LoopbackConnection connection = new(this, encoding);
		lock (_sync)
		{
			_current = connection;
			_connections++;
			_open++;
		}

		if (Prompt is not null)
		{
			_ = connection.Send(Prompt);
		}

		return connection;
	}

	/// <summary>Records that the client side of a connection let go.</summary>
	internal void Released()
	{
		lock (_sync)
		{
			_open--;
		}
	}

	/// <summary>Records what a client wrote.</summary>
	/// <param name="text">The text.</param>
	internal void Record(string text)
	{
		lock (_sync)
		{
			_ = _received.Append(text);
		}
	}

	/// <summary>Records a line the shell received.</summary>
	/// <param name="command">The line without its line ending.</param>
	internal void RecordCommand(string command)
	{
		lock (_sync)
		{
			_commands.Add(command);
		}
	}

	/// <summary>Finds the scripted output of a command.</summary>
	/// <param name="command">The command.</param>
	/// <param name="output">The output with terminal line endings, empty for a command that prints nothing.</param>
	/// <returns><see langword="true"/> when the command was scripted.</returns>
	internal bool TryGetResponse(string command, [NotNullWhen(true)] out string? output)
	{
		lock (_sync)
		{
			return _responses.TryGetValue(command, out output);
		}
	}

	private static bool IsValidPrompt(string prompt)
	{
		string trimmed = prompt.TrimEnd(' ', '\t');
		return trimmed.Length > 0 && !prompt.Contains('\n', StringComparison.Ordinal) && !prompt.Contains('\r', StringComparison.Ordinal) && Array.IndexOf(_promptTerminators, trimmed[^1]) >= 0;
	}

	private LoopbackConnection Latest()
	{
		lock (_sync)
		{
			return _current ?? throw new InvalidOperationException(NO_CONNECTION_MESSAGE);
		}
	}
}
