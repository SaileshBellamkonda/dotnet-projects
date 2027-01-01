// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// A carrier connector that reaches its server through jump hosts.
/// </summary>
/// <remarks>
/// <para>
/// A client tells the connect middleware the place of such a connection in its chain. A connector that does not
/// implement this is one that no jump host carries.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshHopCarrierConnector : ISshCarrierConnector
{
	/// <summary>Gets the place of the connection in the chain.</summary>
	/// <value>The number of jump hosts before the server the connector reaches.</value>
	int Hop { get; }
}
