// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>
/// A session channel that keeps how the program on it ended.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISshSessionClient"/> reads it from the channel it is given. A channel that does not implement it gives a
/// program that ends without an exit status or a signal.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.10.
/// </para>
/// </remarks>
public interface ISshSessionExitSource
{
	/// <summary>Gets how the program ended.</summary>
	/// <value>
	/// <see langword="null"/> while the server has not said. When the server says, it is set before the channel's
	/// <see cref="ISshChannel.Closed"/> completes.
	/// </value>
	SshSessionExit? ProgramExit { get; }
}
