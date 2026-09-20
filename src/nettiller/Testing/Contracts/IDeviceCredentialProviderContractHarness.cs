// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IDeviceCredentialProvider"/> supplies to <see cref="DeviceCredentialProviderContractScenarios"/>: the provider, the devices it has credentials for and the devices it has none for.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the provider side of the seam only: what a provider answers for a device. What the client does with the answer (it takes precedence over the options but not over the credentials of the target, a
/// reference to a secret in a value is decoded afterwards, a failure of the provider reaches the caller as a failed connection) belongs to the client, which has its own tests. A failure message names a member of the credentials
/// and never its value.
/// </para>
/// <para>
/// The harness is created for one scenario and disposed after it, so it can own a vault client or a connection of its own.
/// </para>
/// </remarks>
public interface IDeviceCredentialProviderContractHarness : IAsyncDisposable
{
	/// <summary>Gets the provider under test, as the package registers it.</summary>
	/// <value>The provider; it is shared by every call of the scenario, as the container shares it.</value>
	IDeviceCredentialProvider Provider { get; }

	/// <summary>Gets the devices the provider has credentials for.</summary>
	/// <value>At least one device; the credentials of two devices differ in at least one member, so that an answer for the wrong device is seen. A provider answers the same credentials every time for such a device.</value>
	IReadOnlyList<KnownDeviceCredentials> Known { get; }

	/// <summary>Gets devices the provider has no credentials for.</summary>
	/// <value>At least one device; the provider answers <see langword="null"/> for each, so that the client falls back to the options.</value>
	IReadOnlyList<DeviceTarget> Unknown { get; }
}
