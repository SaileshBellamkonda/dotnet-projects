// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// The settings of TCP forwarding.
/// </summary>
/// <remarks>
/// <para>
/// The number of listeners a connection can hold and the time to connect to a target are limits of the connection.
/// </para>
/// <para>
/// A client and a server of one name each have their own, set in the delegate of their own verb. Settings bound under
/// the name of the builder alone reach neither.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.1.
/// </para>
/// </remarks>
public sealed class SshTcpForwardingOptions
{
	/// <summary>Gets the users who may have a server listen on a port below 1024.</summary>
	/// <value>
	/// User names, compared by their exact characters. It is empty by default, which refuses those ports to every user.
	/// A forwarding policy has to allow the binding too.
	/// </value>
	public ICollection<string> PrivilegedPortUsers { get; } = new HashSet<string>(StringComparer.Ordinal);
}
