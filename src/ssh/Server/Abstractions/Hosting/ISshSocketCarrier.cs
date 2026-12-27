// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>A carrier that is nothing but a connected socket, which a separated server hands to its network process.</summary>
/// <remarks>
/// <para>
/// A listener of a consumer whose carriers are sockets implements this, so that no code in the server's process touches
/// what the client sends. The socket is used as it is: whatever the carrier's stream adds on top of it is
/// left out.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshSocketCarrier : ISshCarrier
{
	/// <summary>Gets the connected stream socket.</summary>
	/// <value>A TCP or Unix domain socket, which the carrier owns.</value>
	Socket Socket { get; }
}
