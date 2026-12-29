// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// A session of a server that can outlive its connection, as the server sees it.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshServerDetachableSession
{
	/// <summary>Gets how the list of connections shows the session while no connection has it.</summary>
	/// <value>
	/// An entry with <see cref="SshServerConnectionInfo.Held"/> set and the identifier of the lost connection, or
	/// <see langword="null"/> while a connection has the session. It holds no secret.
	/// </value>
	SshServerConnectionInfo? Held { get; }

	/// <summary>Ends the session and its program, for an administrator or a server that stops.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the program is disposed.</returns>
	ValueTask EndAsync();
}
