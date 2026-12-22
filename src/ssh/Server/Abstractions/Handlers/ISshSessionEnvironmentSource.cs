// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// Gives environment variables to the programs of a session, such as the address of a forwarded agent or display.
/// </summary>
/// <remarks>
/// <para>
/// The server asks every registered item before it starts the shell, command or subsystem of a session, and puts what
/// they give into <see cref="ISshServerSession.Environment"/>. An instance serves all connections at once.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.4.
/// </para>
/// </remarks>
public interface ISshSessionEnvironmentSource
{
	/// <summary>Gets the variables of one session.</summary>
	/// <param name="session">The session; its environment holds what the client set.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns name and value, empty when there is nothing to add.</returns>
	ValueTask<IReadOnlyDictionary<string, string>> GetVariablesAsync(ISshServerSession session, CancellationToken cancellationToken = default);
}
