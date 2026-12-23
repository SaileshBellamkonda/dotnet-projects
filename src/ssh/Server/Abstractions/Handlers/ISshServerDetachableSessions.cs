// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The sessions of one server that can outlive their connection.
/// </summary>
/// <remarks>
/// <para>
/// The server lists the held ones with its connections, ends one that an administrator disconnects, and ends all of them
/// when it stops or drains.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshServerDetachableSessions
{
	/// <summary>Gets a value indicating whether a session may be held now.</summary>
	/// <value><see langword="false"/> once the server stops or drains.</value>
	bool MayHold { get; }

	/// <summary>Reads or changes the sessions while nothing else does.</summary>
	/// <typeparam name="TResult">What the action returns.</typeparam>
	/// <param name="action">What is done with the sessions. It is short and does not wait for anything.</param>
	/// <returns>What <paramref name="action"/> returned.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="action"/> is <see langword="null"/>.</exception>
	TResult Use<TResult>(Func<ICollection<ISshServerDetachableSession>, TResult> action);
}
