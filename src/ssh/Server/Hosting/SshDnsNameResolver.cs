// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Resolves names as the system does, where no resolver is selected.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshDnsNameResolver : ISshNameResolver
{
	public async ValueTask<IReadOnlyList<IPAddress>> ResolveAsync(string name, CancellationToken cancellationToken = default) =>
		await Dns.GetHostAddressesAsync(name, cancellationToken).ConfigureAwait(false);
}
