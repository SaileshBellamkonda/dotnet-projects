// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// What a session handler starts a program in.
/// </summary>
/// <remarks>
/// <para>
/// The program reads its input from the channel's <see cref="ISshDuplex.Stream"/> and writes its output there and its
/// errors to the extended data stream of <see cref="SshExtendedDataTypes.STANDARD_ERROR"/>. It does not close the
/// channel or send its exit; the libraries do both when the program completes. To end the connection it disconnects
/// <see cref="ISshChannel.Connection"/>.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.2, 6.4 and 6.5.
/// </para>
/// </remarks>
public interface ISshServerSession
{
	/// <summary>Gets the authenticated user.</summary>
	/// <value>The user and how they authenticated.</value>
	SshAuthenticatedUser User { get; }

	/// <summary>Gets the channel.</summary>
	/// <value>Its writes wait while the client does not read, which holds the program back.</value>
	ISshChannel Channel { get; }

	/// <summary>Gets the pseudo-terminal the client asked for.</summary>
	/// <value><see langword="null"/> when it asked for none. Dimensions above 32767 are cut to 32767. A request
	/// whose type holds anything but visible ASCII, or a <c>/</c>, is refused.</value>
	SshTerminalRequest? Terminal { get; }

	/// <summary>Gets the environment variables of the session.</summary>
	/// <value>
	/// Name and value; empty when there are none. They are those the client set and authorization allowed, whose values
	/// are untrusted, and those the registered <see cref="ISshSessionEnvironmentSource"/> items give, which replace a
	/// client's variable of the same name.
	/// </value>
	IReadOnlyDictionary<string, string> Environment { get; }

	/// <summary>Takes how the program tells whether its terminal echoes what is typed.</summary>
	/// <remarks>
	/// While it says that echo is off, what the program reads is left out of a session recording, unless the recorder is
	/// set to keep it. A program that turns echo off, for a password, calls this once before it reads its first input.
	/// For a program that does not, echo counts as on. Nothing happens in a session that is not recorded.
	/// </remarks>
	/// <param name="echoes">Returns whether the terminal echoes now. It is called while input is read and returns at once.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="echoes"/> is <see langword="null"/>.</exception>
	void ReportEcho(Func<bool> echoes);
}
