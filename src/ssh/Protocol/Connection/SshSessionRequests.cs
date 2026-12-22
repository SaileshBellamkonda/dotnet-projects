// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
	/// <summary>Makes a <c>pty-req</c> request.</summary>
	/// <param name="terminal">The terminal type, size and modes.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest PseudoTerminal(SshTerminalRequest terminal, bool wantReply = true) => throw new NotImplementedException();

	/// <summary>Reads a <c>pty-req</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>
	/// The terminal type, size and modes. The modes end at the end marker, at an opcode of 160 or above, or at the last
	/// complete pair.
	/// </returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>pty-req</c>.</exception>
	public static SshTerminalRequest ParsePseudoTerminal(SshRequest request) => throw new NotImplementedException();

	/// <summary>Makes an <c>env</c> request.</summary>
	/// <param name="name">The variable.</param>
	/// <param name="value">Its value.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest EnvironmentVariable(string name, string value, bool wantReply = true) => throw new NotImplementedException();

	/// <summary>Reads an <c>env</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The name and the value, as the peer sent them; policy decides whether they are set.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>env</c>.</exception>
	public static KeyValuePair<string, string> ParseEnvironmentVariable(SshRequest request) => throw new NotImplementedException();

	/// <summary>Makes a <c>shell</c> request.</summary>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest Shell(bool wantReply = true) => throw new NotImplementedException();

	/// <summary>Makes an <c>exec</c> request.</summary>
	/// <param name="command">The command.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest Command(string command, bool wantReply = true) => throw new NotImplementedException();

	/// <summary>Reads an <c>exec</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The command.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>exec</c>.</exception>
	public static string ParseCommand(SshRequest request) => throw new NotImplementedException();

	/// <summary>Makes a <c>subsystem</c> request.</summary>
	/// <param name="name">The subsystem.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest Subsystem(string name, bool wantReply = true) => throw new NotImplementedException();

	/// <summary>Reads a <c>subsystem</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The subsystem name.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>subsystem</c>.</exception>
	public static string ParseSubsystem(SshRequest request) => throw new NotImplementedException();

	/// <summary>Makes a <c>window-change</c> request, which gets no reply.</summary>
	/// <param name="size">The new size.</param>
	/// <returns>The request.</returns>
	public static SshRequest WindowChange(SshTerminalSize size) => throw new NotImplementedException();

	/// <summary>Reads a <c>window-change</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The new size.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>window-change</c>.</exception>
	public static SshTerminalSize ParseWindowChange(SshRequest request) => throw new NotImplementedException();

	/// <summary>Makes a <c>xon-xoff</c> request, which gets no reply.</summary>
	/// <param name="clientCanFlowControl">Whether the client may stop and start the output itself.</param>
	/// <returns>The request.</returns>
	public static SshRequest FlowControl(bool clientCanFlowControl) => throw new NotImplementedException();

	/// <summary>Reads a <c>xon-xoff</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns><see langword="true"/> when the client may stop and start the output itself.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>xon-xoff</c>.</exception>
	public static bool ParseFlowControl(SshRequest request) => throw new NotImplementedException();

	/// <summary>Makes a <c>signal</c> request, which gets no reply.</summary>
	/// <param name="signalName">The signal, without the <c>SIG</c> prefix.</param>
	/// <returns>The request.</returns>
	public static SshRequest Signal(string signalName) => throw new NotImplementedException();

	/// <summary>Reads a <c>signal</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>The signal name, as the peer sent it.</returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>signal</c>.</exception>
	public static string ParseSignal(SshRequest request) => throw new NotImplementedException();

	/// <summary>Makes the request that reports how a program ended, which gets no reply.</summary>
	/// <param name="exit">The end of the program: a status or a signal.</param>
	/// <returns>An <c>exit-signal</c> request when a signal is named, otherwise an <c>exit-status</c> request.</returns>
	/// <exception cref="ArgumentException">Thrown when neither a status nor a signal is given.</exception>
	public static SshRequest Exit(SshSessionExit exit) => throw new NotImplementedException();

	/// <summary>Reads an <c>exit-status</c> or <c>exit-signal</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>How the program ended.</returns>
	/// <exception cref="SshException">Thrown when the request is neither, or is not well formed.</exception>
	public static SshSessionExit ParseExit(SshRequest request) => throw new NotImplementedException();

	/// <summary>Makes a <c>break</c> request.</summary>
	/// <param name="length">The length of the break; zero for the default of the device.</param>
	/// <param name="wantReply">Whether the peer is to reply.</param>
	/// <returns>The request.</returns>
	public static SshRequest Break(TimeSpan length, bool wantReply = true) => throw new NotImplementedException();

	/// <summary>Reads a <c>break</c> request.</summary>
	/// <param name="request">The request of the peer.</param>
	/// <returns>
	/// The length, brought into the range of 500 to 3000 milliseconds; zero stands for the default of the device.
	/// </returns>
	/// <exception cref="SshException">Thrown when the request is not a well formed <c>break</c>.</exception>
	public static TimeSpan ParseBreak(SshRequest request) => throw new NotImplementedException();
}
