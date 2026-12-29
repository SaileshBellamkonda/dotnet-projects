// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Lets code of the host see what the sessions of a running server write, as server administration does for a watch.
/// </summary>
/// <remarks>
/// <para>
/// It hands out output only, so an observer cannot act on a session and sees nothing the client sends. It asks nobody
/// whether the caller may look: whoever exposes it does, and records it. Only shells and commands that the server's own
/// session channel runs are seen, not subsystems. A server is a service of this type, under its name when it has one.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshServerSessionOutput
{
	/// <summary>Hands the output of a connection to an observer from now on.</summary>
	/// <param name="connectionId">The connection, as in <see cref="ISshServerConnections.List"/>.</param>
	/// <param name="observer">What takes the output.</param>
	/// <param name="notice">
	/// Written to the standard error of each session channel that runs a program, now and later while the observer is
	/// there, or empty to tell the user nothing. It is sent without waiting for the client to take it.
	/// </param>
	/// <returns>
	/// What ends the observation when disposed, or <see langword="null"/> when there is no such connection or it has
	/// ended.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	IDisposable? Observe(string connectionId, ISshSessionOutputObserver observer, ReadOnlyMemory<byte> notice);
}
