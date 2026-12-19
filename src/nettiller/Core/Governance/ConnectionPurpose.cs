// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What a connection that an <see cref="IConnectionGuard"/> is asked about is for.
/// </summary>
/// <remarks>
/// <para>
/// A transfer of a file can need two connections to the same device: the session that runs the commands that check, stage and verify, and a connection without a shell that carries the bytes. A guard that counts
/// connections, such as a rate limit, sees both, told apart by this value. A transfer on a platform that carries the file channel on the connection of the shell opens one connection only, because an exec channel on an
/// open connection is not a connect.
/// </para>
/// <para>The numeric values are fixed, because a guard may store or compare them.</para>
/// </remarks>
public enum ConnectionPurpose
{
	/// <summary>A session with a shell: the connection that runs the commands of a call, of a probe, of a detection, of a lease that a caller holds, and the shell of a transfer.</summary>
	Session = 0,

	/// <summary>The connection that carries the bytes of a file transfer: a connection opened without a shell, or, for a session factory that cannot open one, a second full session that serves as the file channel.</summary>
	FileChannel = 1,

	/// <summary>A connection made for an endpoint of a protocol other than the command line. A guard may store the number, and it does not change.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	Endpoint = 2,
}
