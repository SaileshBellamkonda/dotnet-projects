// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>
/// The sessions and programs an authority owns, which a connection opens, asks things of and can attach to.
/// </summary>
/// <remarks>
/// <para>
/// Only identifiers the authority issued are taken; one it never issued ends the connection. The authority parses every
/// request itself and applies authorization, key restrictions, the command a key sets and the limits of the
/// environment, so the protocol side passes on what the client sent and decides nothing.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.2 to 6.10.
/// </para>
/// </remarks>
internal interface ISshServerProgramAuthority
{
	/// <summary>Opens a session for the login, with no program yet.</summary>
	/// <param name="io">What the program reads and writes, or <see langword="null"/> for the channel of its request.</param>
	/// <returns>The identifier of the session.</returns>
	/// <exception cref="InvalidOperationException">Thrown when nobody has logged in or the connection is closing.</exception>
	SshAuthorityProgramId OpenSession(ISshChannel? io);

	/// <summary>Judges a request of a session and does what it asks.</summary>
	/// <param name="program">A session the authority issued.</param>
	/// <param name="channel">The channel the request came on.</param>
	/// <param name="request">The request as the client sent it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the request was refused.</returns>
	ValueTask<bool> RequestAsync(SshAuthorityProgramId program, ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gets whether a program has started in a session.</summary>
	/// <param name="program">A session the authority issued.</param>
	/// <returns><see langword="true"/> when it has.</returns>
	bool HasProgram(SshAuthorityProgramId program);

	/// <summary>Lets no program start in a session any more.</summary>
	/// <param name="program">A session the authority issued.</param>
	/// <returns><see langword="true"/> when one has started.</returns>
	bool Seal(SshAuthorityProgramId program);

	/// <summary>Waits for the program of a session to end and records how it did.</summary>
	/// <param name="program">A session the authority issued.</param>
	/// <param name="abandoned">A task whose completion ends the wait.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns how the program ended, or <see langword="null"/> when there is none
	/// or the wait was abandoned.
	/// </returns>
	ValueTask<SshSessionExit?> WaitForExitAsync(SshAuthorityProgramId program, Task abandoned);

	/// <summary>Ends the program of a session and completes its recording.</summary>
	/// <param name="program">A session the authority issued.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the program has ended.</returns>
	ValueTask EndAsync(SshAuthorityProgramId program);

	/// <summary>Forgets a session, whose channel has closed.</summary>
	/// <param name="program">A session the authority issued.</param>
	void CloseSession(SshAuthorityProgramId program);

	/// <summary>Judges whether this login may take over a session another authority holds.</summary>
	/// <param name="holder">The authority that holds the session.</param>
	/// <param name="program">A session <paramref name="holder"/> issued.</param>
	/// <param name="connection">The connection that asks.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision.</returns>
	ValueTask<SshSessionAttachDecision> AuthorizeAttachAsync(
		ISshServerProgramAuthority holder,
		SshAuthorityProgramId program,
		ISshConnection connection,
		CancellationToken cancellationToken = default);

	/// <summary>Takes over a session whose attach this authority has allowed.</summary>
	/// <param name="holder">The authority that holds the session.</param>
	/// <param name="program">A session <paramref name="holder"/> issued.</param>
	/// <returns>The identifier of the session here.</returns>
	/// <exception cref="InvalidOperationException">Thrown when no attach of it was allowed.</exception>
	SshAuthorityProgramId Attach(ISshServerProgramAuthority holder, SshAuthorityProgramId program);
}
