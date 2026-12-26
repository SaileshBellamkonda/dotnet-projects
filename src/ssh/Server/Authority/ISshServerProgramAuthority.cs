// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The programs and streams an authority owns, which a connection attaches to and can detach from.</summary>
/// <remarks>
/// <para>
/// Only identifiers the authority issued are taken. A detached program keeps running until the authority ends it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal interface ISshServerProgramAuthority
{
	/// <summary>Attaches the connection to a program.</summary>
	/// <param name="program">A program the authority issued to this login.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the streams of the program.</returns>
	ValueTask<IReadOnlyList<SshAuthorityStreamId>> AttachAsync(SshAuthorityProgramId program, CancellationToken cancellationToken = default);

	/// <summary>Detaches the connection from a program.</summary>
	/// <param name="program">A program the connection is attached to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the program is detached.</returns>
	ValueTask DetachAsync(SshAuthorityProgramId program, CancellationToken cancellationToken = default);
}
