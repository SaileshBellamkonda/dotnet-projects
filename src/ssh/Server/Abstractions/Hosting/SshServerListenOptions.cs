// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Where the built-in listener of a server listens.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it, and it is read when the server starts.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.
/// </para>
/// </remarks>
public sealed class SshServerListenOptions
{
	/// <summary>Gets the addresses to listen on.</summary>
	/// <value>IP addresses as text; empty, the default, for every address of the host.</value>
	public IList<string> Addresses { get; } = [];

	/// <summary>Gets or sets the port.</summary>
	/// <value>
	/// From 0 to 65535; 22 by default. 0 lets the system choose a free port, which
	/// <see cref="ISshServerListener.LocalEndPoint"/> gives when there is one address. A server does not start with a
	/// value outside the range.
	/// </value>
	public int Port { get; set; } = 22;
}
