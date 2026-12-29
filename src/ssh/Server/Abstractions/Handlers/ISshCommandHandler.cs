// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// Starts the command of an <c>exec</c> request.
/// </summary>
/// <remarks>
/// <para>
/// It is called after authorization allowed the command. Without one, <c>exec</c> is answered with failure. An instance
/// serves all connections at once.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.5.
/// </para>
/// </remarks>
public interface ISshCommandHandler
{
	/// <summary>Starts a command.</summary>
	/// <param name="session">The session.</param>
	/// <param name="command">
	/// The command exactly as the client sent it, the same text authorization was asked about. A command that is not
	/// valid UTF-8 or holds a null character is refused before. No shell has parsed it and it is untrusted.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It is cancelled when the
	/// channel or the connection ends before the program started.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the running program, which the libraries dispose. The peer is
	/// told of success when the task completes, and of failure when it throws.
	/// </returns>
	ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default);
}
