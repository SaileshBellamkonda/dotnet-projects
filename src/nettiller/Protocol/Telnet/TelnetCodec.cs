// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The RFC 854/855 byte-level codec of the Telnet transport: unescapes <c>IAC</c>, refuses every option the device asks for, discards subnegotiation without storing it, drops NUL, takes XON and XOFF
/// out of the data (and reports them as flow control), escapes <c>IAC</c> in outgoing data, and ends the lines of outgoing text the way the network virtual terminal does. It parses bytes from an untrusted device, so every part of it is bounded.
/// </summary>
/// <remarks>
/// <para>
/// <b>Refusal.</b> The codec accepts no option, so it answers <c>DO option</c> with <c>WONT option</c> and <c>WILL option</c> with <c>DONT option</c>. A <c>DONT</c> or <c>WONT</c> needs no
/// answer because nothing is enabled. A request for a state the codec is already in is not answered again (RFC 1143): a device that repeats <c>DO option</c> gets one <c>WONT option</c>, until
/// it sends <c>DONT option</c> in between. Without this rule a device could make two peers that both answer every request talk to each other for ever.
/// </para>
/// <para>
/// <b>Bounds.</b> A subnegotiation is never stored: only whether the parser is inside one is kept, and its content is discarded. One that runs longer than
/// <see cref="MAX_SUBNEGOTIATION_BYTES"/> without its terminating <c>IAC SE</c>, and a device that makes the codec send more than <see cref="MAX_NEGOTIATION_REPLIES"/> replies, is a violation
/// (<see cref="Violation"/>): the codec stops, and the transport closes the connection. Output is never longer than input, so a buffer of the size of the input is always enough.
/// </para>
/// <para>
/// <b>Flow control.</b> XON (0x11) and XOFF (0x13) are link-level flow control characters, not text, so they never reach the application data: prompts, echo matching, configuration comparison and
/// transcripts see exactly what they saw before. The codec only reports them: <see cref="IsOutputHeld"/> is <see langword="true"/> from an XOFF until the next XON, and <see cref="XoffInLastChunk"/> tells the
/// transport which chunk carried an XOFF, so the transport can hold its own writes (see <see cref="TelnetTransport"/>). The codec negotiates no option, so it does not negotiate the remote flow-control
/// option of RFC 1372 (option 33, which it refuses like every other): XON and XOFF are honoured whenever the device sends them, the convention of a terminal line.
/// </para>
/// <para>One instance is stateful across chunks, so a sequence split over two socket reads decodes the same as one that arrived whole. Instances are not thread-safe.</para>
/// </remarks>
internal sealed class TelnetCodec
{
	/// <summary>Interpret As Command: introduces every Telnet protocol sequence.</summary>
	internal const byte IAC = 255;

	/// <summary>Refuse to enable an option locally, in answer to <see cref="DO"/> or on its own.</summary>
	internal const byte WONT = 252;

	/// <summary>Refuse to enable an option remotely, in answer to <see cref="WILL"/> or on its own.</summary>
	internal const byte DONT = 254;

	/// <summary>Request that an option be enabled locally.</summary>
	internal const byte DO = 253;

	/// <summary>Request that an option be enabled remotely.</summary>
	internal const byte WILL = 251;

	/// <summary>Begins a subnegotiation, terminated by <see cref="IAC"/> <see cref="SE"/>.</summary>
	internal const byte SB = 250;

	/// <summary>Ends a subnegotiation begun by <see cref="SB"/>.</summary>
	internal const byte SE = 240;

	/// <summary>The longest subnegotiation, counted in bytes on the wire between <c>IAC SB</c> and the terminating <c>IAC SE</c>, before the codec reports a violation.</summary>
	internal const int MAX_SUBNEGOTIATION_BYTES = 4096;

	/// <summary>The most replies the codec sends over the life of a connection before it reports a violation.</summary>
	internal const int MAX_NEGOTIATION_REPLIES = 1000;

	private const byte NUL = 0;

	private const byte XON = 0x11;

	private const byte XOFF = 0x13;

	private const int OPTION_COUNT = 256;

	private readonly bool[] _refusedLocal = new bool[OPTION_COUNT];

	private readonly bool[] _refusedRemote = new bool[OPTION_COUNT];

	private State _state = State.Data;

	private byte _pendingCommand;

	private int _subnegotiationBytes;

	private int _replyCount;

	private enum State
	{
		Data,
		Iac,
		Negotiate,
		Subnegotiation,
		SubnegotiationIac,
	}

	/// <summary>Gets the bound the device broke.</summary>
	/// <value><see cref="TelnetViolation.None"/> until a bound is broken; after that the codec decodes nothing more.</value>
	internal TelnetViolation Violation { get; private set; }

	/// <summary>Gets whether the device has asked for the output to stop.</summary>
	/// <value><see langword="true"/> from an XOFF byte until the next XON byte; the bytes themselves never reach the application data.</value>
	internal bool IsOutputHeld { get; private set; }

	/// <summary>Gets whether the last call of <see cref="Decode"/> met an XOFF byte.</summary>
	/// <value><see langword="true"/> when the chunk held at least one XOFF byte; it tells a new request to stop from an old one that has not been answered with XON.</value>
	internal bool XoffInLastChunk { get; private set; }

	/// <summary>Gets the number of replies the codec has produced so far.</summary>
	/// <value>A count from 0 to <see cref="MAX_NEGOTIATION_REPLIES"/>.</value>
	internal int RepliesSent => _replyCount;

	/// <summary>Decodes one chunk of received bytes, continuing the state left by any earlier chunk.</summary>
	/// <param name="input">The bytes just received, in order.</param>
	/// <param name="output">The buffer that receives the decoded application bytes; at least as long as <paramref name="input"/> (decoding never expands the data).</param>
	/// <param name="replies">Receives the <c>(command, option)</c> pairs to answer with, in order, each sent as <see cref="IAC"/> <c>command</c> <c>option</c>; the caller clears it between calls.</param>
	/// <returns>The number of bytes written to <paramref name="output"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="replies"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="output"/> is shorter than <paramref name="input"/>.</exception>
	/// <remarks>When a bound is broken, <see cref="Violation"/> is set, the rest of the chunk is ignored, and the bytes decoded before the break are returned.</remarks>
	internal int Decode(ReadOnlySpan<byte> input, Span<byte> output, List<(byte Command, byte Option)> replies)
	{
		ArgumentNullException.ThrowIfNull(replies);
		if (output.Length < input.Length)
		{
			throw new ArgumentException("The output buffer must be at least as long as the input.", nameof(output));
		}

		XoffInLastChunk = false;
		if (Violation != TelnetViolation.None)
		{
			return 0;
		}

		int written = 0;
		foreach (byte b in input)
		{
			switch (_state)
			{
				case State.Data:
					if (b == IAC)
					{
						_state = State.Iac;
					}
					else if (b == XOFF)
					{
						IsOutputHeld = true;
						XoffInLastChunk = true;
					}
					else if (b == XON)
					{
						IsOutputHeld = false;
					}
					else if (b != NUL)
					{
						output[written++] = b;
					}

					break;

				case State.Iac:
					if (b == IAC)
					{
						// An escaped literal 0xFF in the data stream.
						output[written++] = IAC;
						_state = State.Data;
					}
					else if (b is DO or DONT or WILL or WONT)
					{
						_pendingCommand = b;
						_state = State.Negotiate;
					}
					else if (b == SB)
					{
						_subnegotiationBytes = 0;
						_state = State.Subnegotiation;
					}
					else
					{
						// A single-byte command (NOP, AYT, EC, EL, GA, IP, AO, BRK, DM) or an unrecognized byte: consumed, no reply.
						_state = State.Data;
					}

					break;

				case State.Negotiate:
					_state = State.Data;
					if (!Negotiate(_pendingCommand, b, replies))
					{
						return written;
					}

					break;

				case State.Subnegotiation:
					if (b == IAC)
					{
						_state = State.SubnegotiationIac;
					}
					else if (!CountSubnegotiationBytes(1))
					{
						return written;
					}

					break;

				case State.SubnegotiationIac:
					if (b == SE)
					{
						_state = State.Data;
					}
					else
					{
						// IAC IAC (an escaped 0xFF inside the subnegotiation) or a malformed sequence: either way still inside, and both bytes count.
						_state = State.Subnegotiation;
						if (!CountSubnegotiationBytes(2))
						{
							return written;
						}
					}

					break;
			}
		}

		return written;
	}

	/// <summary>Ends every line of outgoing text with a carriage return and a line feed, the end of line of the network virtual terminal.</summary>
	/// <param name="text">The text about to be written.</param>
	/// <returns><paramref name="text"/> itself when it holds no line feed that is not already preceded by a carriage return; otherwise a copy of exactly the right size in which each such line feed is preceded by a carriage return. A carriage return on its own and a pair that is already there are left alone.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>The text is judged on its own: a line feed at the start of it counts as a bare one, whatever an earlier write ended with. A platform that ends the user name or the password with a carriage return alone writes the Enter key as a line feed in the next write, and that is a line of its own, not the second half of the pair before it.</remarks>
	internal static string EndLines(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		int bare = 0;
		for (int index = 0; index < text.Length; index++)
		{
			if (IsBareLineFeed(text, index))
			{
				bare++;
			}
		}

		if (bare == 0)
		{
			return text;
		}

		return string.Create(text.Length + bare, text, static (destination, source) =>
		{
			int position = 0;
			for (int index = 0; index < source.Length; index++)
			{
				if (IsBareLineFeed(source, index))
				{
					destination[position++] = '\r';
				}

				destination[position++] = source[index];
			}
		});
	}

	private static bool IsBareLineFeed(string text, int index) => text[index] == '\n' && (index == 0 || text[index - 1] != '\r');

	/// <summary>Doubles every <see cref="IAC"/> byte in outgoing data, so the device does not mistake it for the start of a command.</summary>
	/// <param name="data">The encoded bytes about to be written.</param>
	/// <returns><paramref name="data"/> itself when it holds no <see cref="IAC"/> byte; otherwise a copy of exactly the right size with every occurrence doubled.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
	internal static byte[] EscapeForWrite(byte[] data)
	{
		ArgumentNullException.ThrowIfNull(data);

		int count = data.AsSpan().Count(IAC);
		if (count == 0)
		{
			return data;
		}

		byte[] escaped = new byte[data.Length + count];
		int index = 0;
		foreach (byte b in data)
		{
			escaped[index++] = b;
			if (b == IAC)
			{
				escaped[index++] = IAC;
			}
		}

		return escaped;
	}

	private bool Negotiate(byte command, byte option, List<(byte Command, byte Option)> replies)
	{
		switch (command)
		{
			case DO:
				if (!_refusedLocal[option])
				{
					if (!TryReply(WONT, option, replies))
					{
						return false;
					}

					_refusedLocal[option] = true;
				}

				break;
			case WILL:
				if (!_refusedRemote[option])
				{
					if (!TryReply(DONT, option, replies))
					{
						return false;
					}

					_refusedRemote[option] = true;
				}

				break;
			case DONT:
				// The device withdrew its request: a new DO for this option is answered again.
				_refusedLocal[option] = false;
				break;
			default:
				_refusedRemote[option] = false;
				break;
		}

		return true;
	}

	private bool TryReply(byte command, byte option, List<(byte Command, byte Option)> replies)
	{
		if (_replyCount >= MAX_NEGOTIATION_REPLIES)
		{
			Violation = TelnetViolation.TooManyNegotiations;
			return false;
		}

		_replyCount++;
		replies.Add((command, option));
		return true;
	}

	private bool CountSubnegotiationBytes(int count)
	{
		_subnegotiationBytes += count;
		if (_subnegotiationBytes > MAX_SUBNEGOTIATION_BYTES)
		{
			Violation = TelnetViolation.SubnegotiationTooLong;
			return false;
		}

		return true;
	}
}
