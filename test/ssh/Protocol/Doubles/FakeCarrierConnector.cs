// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A carrier connector as a consumer would supply one; it connects nowhere.</summary>
internal sealed class FakeCarrierConnector : ISshCarrierConnector
{
	public ValueTask<ISshCarrier> ConnectAsync(DnsEndPoint target, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not used by these tests.");
}
