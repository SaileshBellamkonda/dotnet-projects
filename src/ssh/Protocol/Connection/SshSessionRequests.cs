// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Frozen;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Registry;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// Makes and reads the channel requests of a session, which a client and a server share.
/// </summary>
/// <remarks>
/// <para>
/// A method that makes a request returns the value to hand to <see cref="ISshChannel.SendRequestAsync"/>. A method
/// that reads one takes a request of a peer, whose data is untrusted: it throws <see cref="SshException"/> when the
/// request has another name or its data is not well formed, and reads nothing past the data.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6; RFC 4254 section 8; RFC 4335 section 3; RFC 8160 section 3.
/// </para>
/// </remarks>
public static class SshSessionRequests
{
	private const byte MODES_END = 0;
	private const byte MODES_STOP = 160;
	private const uint SHORTEST_BREAK = 500;
	private const uint LONGEST_BREAK = 3000;

	private static readonly FrozenSet<string> s_signals = new[]
	{
		SshSignalNames.ABORT, SshSignalNames.ALARM, SshSignalNames.FLOATING_POINT, SshSignalNames.HANG_UP,
		SshSignalNames.ILLEGAL_INSTRUCTION, SshSignalNames.INTERRUPT, SshSignalNames.KILL, SshSignalNames.PIPE,
		SshSignalNames.QUIT, SshSignalNames.SEGMENTATION_VIOLATION, SshSignalNames.TERMINATE, SshSignalNames.USER_1,
		SshSignalNames.USER_2,
	}.ToFrozenSet(StringComparer.Ordinal);

	/// <summary>Makes a <c>pty-req</c> request.</summary>
	/// <param name="terminal">The terminal type, size and modes.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest PseudoTerminal(SshTerminalRequest terminal, bool wantReply = true)
	{
		ArgumentNullException.ThrowIfNull(terminal);
		ArrayBufferWriter<byte> modes = new();
		SshDataWriter mode = new(modes);

		foreach (SshTerminalMode entry in terminal.Modes)
		{
			// RFC 4254 section 8: 0 ends the modes, and at 160 the reader stops.
			if (entry.Opcode is MODES_END or >= MODES_STOP)
			{
				throw new ArgumentException("A terminal mode has an opcode from 1 to 159.", nameof(terminal));
			}

			mode.WriteByte(entry.Opcode);
			mode.WriteUInt32(entry.Value);
		}

		mode.WriteByte(MODES_END);
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteString(terminal.Type);
		WriteSize(ref writer, terminal.Size);
		writer.WriteString(modes.WrittenSpan);

		return Request(SshSessionRequestNames.PSEUDO_TERMINAL, data, wantReply);
	}

	/// <summary>Reads a <c>pty-req</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>
	/// The terminal type, size and modes. The modes end at the end marker, at an opcode of 160 or above, or at the last
	/// complete pair.
	/// </returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>pty-req</c>.</exception>
	public static SshTerminalRequest ParsePseudoTerminal(SshRequest request)
	{
		SshDataReader reader = Open(request, SshSessionRequestNames.PSEUDO_TERMINAL);
		string type = reader.ReadText();
		SshTerminalSize size = ReadSize(ref reader);
		SshDataReader modes = new(reader.ReadString());
		End(ref reader);
		List<SshTerminalMode> entries = [];

		// Gap CON-G11.
		// A string that ends early, within an argument or before the end marker, gives the complete pairs.
		while (modes.Remaining > sizeof(uint))
		{
			byte opcode = modes.ReadByte();

			if (opcode is MODES_END or >= MODES_STOP)
			{
				break;
			}

			// Gap CON-G12.
			entries.Add(new SshTerminalMode(opcode, modes.ReadUInt32()));
		}

		return new SshTerminalRequest { Type = type, Size = size, Modes = entries };
	}

	/// <summary>Makes an <c>env</c> request.</summary>
	/// <param name="name">The variable.</param>
	/// <param name="value">Its value.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest EnvironmentVariable(string name, string value, bool wantReply = true)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentNullException.ThrowIfNull(value);
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteString(name);
		writer.WriteString(value);

		return Request(SshSessionRequestNames.ENVIRONMENT, data, wantReply);
	}

	/// <summary>Reads an <c>env</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The name and the value, as the peer sent them; policy decides whether they are set.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>env</c>.</exception>
	public static KeyValuePair<string, string> ParseEnvironmentVariable(SshRequest request)
	{
		SshDataReader reader = Open(request, SshSessionRequestNames.ENVIRONMENT);
		string name = reader.ReadText();
		string value = reader.ReadText();
		End(ref reader);

		return new KeyValuePair<string, string>(name, value);
	}

	/// <summary>Makes a <c>shell</c> request.</summary>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest Shell(bool wantReply = true) => new(SshSessionRequestNames.SHELL, default, wantReply);

	/// <summary>Makes an <c>exec</c> request.</summary>
	/// <param name="command">The command.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest Command(string command, bool wantReply = true)
	{
		ArgumentNullException.ThrowIfNull(command);

		return Text(SshSessionRequestNames.EXEC, command, wantReply);
	}

	/// <summary>Reads an <c>exec</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The command.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>exec</c>.</exception>
	public static string ParseCommand(SshRequest request) => ParseText(request, SshSessionRequestNames.EXEC);

	/// <summary>Makes a <c>subsystem</c> request.</summary>
	/// <param name="name">The subsystem.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest Subsystem(string name, bool wantReply = true)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		return Text(SshSessionRequestNames.SUBSYSTEM, name, wantReply);
	}

	/// <summary>Reads a <c>subsystem</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The subsystem name.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>subsystem</c>.</exception>
	public static string ParseSubsystem(SshRequest request) => ParseText(request, SshSessionRequestNames.SUBSYSTEM);

	/// <summary>Makes a <c>window-change</c> request, which gets no reply.</summary>
	/// <param name="size">The new size.</param>
	/// <returns>The request.</returns>
	public static SshRequest WindowChange(SshTerminalSize size)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		WriteSize(ref writer, size);

		return Request(SshSessionRequestNames.WINDOW_CHANGE, data, wantReply: false);
	}

	/// <summary>Reads a <c>window-change</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The new size.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>window-change</c>.</exception>
	public static SshTerminalSize ParseWindowChange(SshRequest request)
	{
		SshDataReader reader = Open(request, SshSessionRequestNames.WINDOW_CHANGE);
		SshTerminalSize size = ReadSize(ref reader);
		End(ref reader);

		return size;
	}

	/// <summary>Makes a <c>xon-xoff</c> request, which gets no reply.</summary>
	/// <param name="clientCanFlowControl">Whether the client may stop and start the output itself.</param>
	/// <returns>The request.</returns>
	public static SshRequest FlowControl(bool clientCanFlowControl) =>
		new(SshSessionRequestNames.FLOW_CONTROL, new byte[] { clientCanFlowControl ? (byte)1 : (byte)0 }, WantReply: false);

	/// <summary>Reads a <c>xon-xoff</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns><see langword="true"/> when the client may stop and start the output itself.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>xon-xoff</c>.</exception>
	public static bool ParseFlowControl(SshRequest request)
	{
		SshDataReader reader = Open(request, SshSessionRequestNames.FLOW_CONTROL);
		bool clientCanFlowControl = reader.ReadBoolean();
		End(ref reader);

		return clientCanFlowControl;
	}

	/// <summary>Makes a <c>signal</c> request, which gets no reply.</summary>
	/// <param name="signalName">The signal, without the <c>SIG</c> prefix.</param>
	/// <returns>The request.</returns>
	public static SshRequest Signal(string signalName)
	{
		ArgumentNullException.ThrowIfNull(signalName);

		// Gap CON-G16.
		if (!IsSignalName(signalName))
		{
			throw new ArgumentException("A signal name is one of the listed ones, without SIG, or name@domain.", nameof(signalName));
		}

		return Text(SshSessionRequestNames.SIGNAL, signalName, wantReply: false);
	}

	/// <summary>Reads a <c>signal</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The signal name, as the peer sent it.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>signal</c>.</exception>
	public static string ParseSignal(SshRequest request) => ParseText(request, SshSessionRequestNames.SIGNAL);

	/// <summary>Makes the request that reports how a program ended, which gets no reply.</summary>
	/// <param name="exit">The end of the program: a status or a signal.</param>
	/// <returns>An <c>exit-signal</c> request when a signal is named, otherwise an <c>exit-status</c> request.</returns>
	/// <exception cref="ArgumentException">Thrown when neither a status nor a signal is given.</exception>
	public static SshRequest Exit(SshSessionExit exit)
	{
		ArgumentNullException.ThrowIfNull(exit);
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);

		if (exit.SignalName is string signal)
		{
			writer.WriteString(signal);
			writer.WriteBoolean(exit.CoreDumped);
			writer.WriteString(exit.ErrorMessage);
			writer.WriteString(string.Empty);

			return Request(SshSessionRequestNames.EXIT_SIGNAL, data, wantReply: false);
		}

		writer.WriteUInt32(exit.ExitStatus ?? throw new ArgumentException("A program ends with a status or a signal.", nameof(exit)));

		return Request(SshSessionRequestNames.EXIT_STATUS, data, wantReply: false);
	}

	/// <summary>Reads an <c>exit-status</c> or <c>exit-signal</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>How the program ended.</returns>
	/// <exception cref="SshException">Thrown when the request is neither, or is not well formed.</exception>
	public static SshSessionExit ParseExit(SshRequest request)
	{
		if (request.Name == SshSessionRequestNames.EXIT_STATUS)
		{
			SshDataReader status = Open(request, SshSessionRequestNames.EXIT_STATUS);
			uint code = status.ReadUInt32();
			End(ref status);

			return new SshSessionExit { ExitStatus = code };
		}

		SshDataReader reader = Open(request, SshSessionRequestNames.EXIT_SIGNAL);
		string signal = reader.ReadText();
		bool coreDumped = reader.ReadBoolean();
		string message = reader.ReadText();
		reader.ReadString();
		End(ref reader);

		return new SshSessionExit { SignalName = signal, CoreDumped = coreDumped, ErrorMessage = message };
	}

	/// <summary>Makes a <c>break</c> request.</summary>
	/// <param name="length">The length of the break; zero for the default of the device.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest Break(TimeSpan length, bool wantReply = true)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(length, TimeSpan.Zero);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(length, TimeSpan.FromMilliseconds(uint.MaxValue));
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteUInt32((uint)length.TotalMilliseconds);

		return Request(SshSessionRequestNames.BREAK, data, wantReply);
	}

	/// <summary>Reads a <c>break</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>
	/// The length, brought into the range of 500 to 3000 milliseconds; zero stands for the default of the device.
	/// </returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>break</c>.</exception>
	public static TimeSpan ParseBreak(SshRequest request)
	{
		SshDataReader reader = Open(request, SshSessionRequestNames.BREAK);
		uint milliseconds = reader.ReadUInt32();
		End(ref reader);

		// RFC 4335 section 3.
		return milliseconds == 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(Math.Clamp(milliseconds, SHORTEST_BREAK, LONGEST_BREAK));
	}

	/// <summary>Tells whether a signal name is one of RFC 4254 section 6.10 or a private one.</summary>
	internal static bool IsSignalName(string? name) =>
		SshNames.IsValid(name) && (s_signals.Contains(name!) || name!.Contains('@', StringComparison.Ordinal));

	private static SshRequest Request(string name, ArrayBufferWriter<byte> data, bool wantReply) => new(name, data.WrittenSpan.ToArray(), wantReply);

	private static SshRequest Text(string name, string value, bool wantReply)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteString(value);

		return Request(name, data, wantReply);
	}

	private static string ParseText(SshRequest request, string name)
	{
		SshDataReader reader = Open(request, name);
		string value = reader.ReadText();
		End(ref reader);

		return value;
	}

	private static SshDataReader Open(SshRequest request, string name) => request.Name == name
		? new SshDataReader(request.Data.Span)
		: throw Malformed("The request has another name.");

	private static void End(ref SshDataReader reader)
	{
		if (reader.Remaining != 0)
		{
			throw Malformed("The request has data after its last field.");
		}
	}

	private static SshException Malformed(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	private static void WriteSize(ref SshDataWriter writer, SshTerminalSize size)
	{
		writer.WriteUInt32(size.Columns);
		writer.WriteUInt32(size.Rows);
		writer.WriteUInt32(size.PixelWidth);
		writer.WriteUInt32(size.PixelHeight);
	}

	private static SshTerminalSize ReadSize(ref SshDataReader reader) =>
		new(reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32());
}
