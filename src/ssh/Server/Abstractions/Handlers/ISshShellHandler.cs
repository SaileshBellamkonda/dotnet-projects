// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// Starts the shell of a session.
/// </summary>
/// <remarks>
/// <para>
/// It is called after authorization allowed the request. Without one, <c>shell</c> is answered with failure, and so is a
/// pseudo-terminal request when there is no command handler either. An instance serves all connections at once.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.5.
/// </para>
/// </remarks>
public interface ISshShellHandler
{
	/// <summary>Starts a shell.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It is cancelled when the
	/// channel or the connection ends before the program started.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the running program, which the libraries dispose. The peer is
	/// told of success when the task completes, and of failure when it throws.
	/// </returns>
	ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default);
}
