// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// An attempt to make a lost connection again.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshReconnectAttempt
{
	/// <summary>Gets what the connection is made with.</summary>
	/// <value>The identity.</value>
	public required SshConnectionIdentity Identity { get; init; }

	/// <summary>Gets the number of the attempt.</summary>
	/// <value>1 for the first after the loss; a success starts the count again.</value>
	public required int Number { get; init; }

	/// <summary>Gets what went wrong last.</summary>
	/// <value>The loss of the connection, or the failure of the previous attempt.</value>
	public required Exception Error { get; init; }
}
