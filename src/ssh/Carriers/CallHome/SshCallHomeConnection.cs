// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// An authenticated connection to a server that called.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshCallHomeConnection
{
	/// <summary>Gets the registered server that called.</summary>
	/// <value>The entry of <see cref="SshCallHomeListenerOptions.Servers"/> whose host trust accepted the key.</value>
	public required SshConnectionIdentity Server { get; init; }

	/// <summary>Gets the connection, in the client's role.</summary>
	/// <value>The receiver owns it.</value>
	public required ISshConnection Connection { get; init; }

	/// <summary>Gets the address the server called from.</summary>
	/// <value>It does not tell who the server is.</value>
	public EndPoint? RemoteEndPoint { get; init; }
}
