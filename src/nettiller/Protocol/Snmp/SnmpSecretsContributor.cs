// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Transport;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The SNMP secrets of one call, for a masker of the texts of that call: the community and the two secrets of the user.</summary>
/// <remarks>
/// They come with the credentials of a call and not with the options of a domain, so an instance is made for a call and none is registered. The runner already masks the credentials of a call in what it
/// records; this is for the texts the package masks itself.
/// </remarks>
/// <param name="credentials">The credentials of the call.</param>
internal sealed class SnmpSecretsContributor(DeviceCredentials credentials) : ISecretsContributor
{
	/// <inheritdoc/>
	public IEnumerable<string?> GetSecrets() =>
	[
		credentials.Password,
		credentials.Additional?.GetValueOrDefault(SnmpUsmCredentials.AUTH_SECRET),
		credentials.Additional?.GetValueOrDefault(SnmpUsmCredentials.PRIV_SECRET),
	];
}
