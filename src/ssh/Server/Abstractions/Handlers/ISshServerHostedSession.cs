// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// A session a server runs over a channel that a handler provides.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.
/// </para>
/// </remarks>
public interface ISshServerHostedSession
{
	/// <summary>Gets the user that started the session.</summary>
	/// <value>The user and how they authenticated.</value>
	SshAuthenticatedUser User { get; }

	/// <summary>Gets the handlers of the requests of a new session.</summary>
	/// <value>They go on the channel that is accepted for it.</value>
	IReadOnlyList<ISshChannelRequestHandler> RequestHandlers { get; }

	/// <summary>Gets a value indicating whether a shell or command has started.</summary>
	/// <value>It stays <see langword="true"/> once it has.</value>
	bool HasProgram { get; }

	/// <summary>Runs the session until its program has ended or the provided channel closed.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that gives the session up.</param>
	/// <returns>A <see cref="Task"/> that completes when the session is over and its program disposed.</returns>
	Task RunAsync(CancellationToken cancellationToken = default);
}
