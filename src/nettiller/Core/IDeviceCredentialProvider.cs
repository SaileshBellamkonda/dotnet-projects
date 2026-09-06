// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Supplies credentials for a device on demand, for example from a secret vault.
/// </summary>
/// <remarks>
/// Optional. When registered it takes precedence over <see cref="NetTillerOptions"/> credentials but not over
/// <see cref="DeviceTarget.Credentials"/>. The password, the enable secret and the key material that it returns can be secret references (see <see cref="ISecretDecoder"/>), which are decoded
/// when the connection is resolved, after the provider has answered.
/// </remarks>
public interface IDeviceCredentialProvider
{
	/// <summary>
	/// Gets the credentials to use for <paramref name="target"/>.
	/// </summary>
	/// <param name="target">The device being connected to.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The credentials, or <see langword="null"/> to fall back to <see cref="NetTillerOptions"/>.</returns>
	ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default);
}
