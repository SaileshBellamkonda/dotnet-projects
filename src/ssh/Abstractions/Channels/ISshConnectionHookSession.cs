// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// The part a connection hook takes in one connection.
/// </summary>
/// <remarks>
/// <para>
/// It is made for one connection and used by no other. What it throws ends its part, is logged, and leaves the
/// connection and what it checks as they are.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[Experimental("GBSSH007", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/host-key-rotation.html")]
public interface ISshConnectionHookSession
{
	/// <summary>Gets the global requests the hook answers on this connection.</summary>
	/// <value>
	/// Read once, before the connection starts, so that nothing the peer sends is missed. A name that is answered
	/// already ends the part of the hook.
	/// </value>
	IReadOnlyList<ISshGlobalRequestHandler> GlobalRequestHandlers { get; }

	/// <summary>Is told that the connection runs, which is after authentication.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that is cancelled when the connection ends.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the hook has done what it does at the start.</returns>
	ValueTask StartedAsync(ISshConnection connection, CancellationToken cancellationToken);
}
