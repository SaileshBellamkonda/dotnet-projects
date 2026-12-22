// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Registry;

/// <summary>
/// A registry of its own, for a client or server that is set up without a container.
/// </summary>
/// <remarks>
/// <para>
/// A new instance is empty.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.1.
/// </para>
/// </remarks>
public sealed class SshRegistry : ISshRegistry
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshRegistry"/> class.
	/// </summary>
	public SshRegistry()
	{
	}

	/// <inheritdoc/>
	public ISshRegistryList<ISshKeyExchangeAlgorithm> KeyExchanges { get; } = new SshRegistryList<ISshKeyExchangeAlgorithm>(static item => item.Name);

	/// <inheritdoc/>
	public ISshRegistryList<ISshPublicKeyAlgorithm> PublicKeyAlgorithms { get; } = new SshRegistryList<ISshPublicKeyAlgorithm>(static item => item.Name);

	/// <inheritdoc/>
	public ISshRegistryList<ISshCipherAlgorithm> Ciphers { get; } = new SshRegistryList<ISshCipherAlgorithm>(static item => item.Name);

	/// <inheritdoc/>
	public ISshRegistryList<ISshMacAlgorithm> Macs { get; } = new SshRegistryList<ISshMacAlgorithm>(static item => item.Name);

	/// <inheritdoc/>
	public ISshRegistryList<ISshCompressionAlgorithm> Compressions { get; } = new SshRegistryList<ISshCompressionAlgorithm>(static item => item.Name);

	/// <inheritdoc/>
	public ISshRegistryList<ISshKeyType> KeyTypes { get; } = new SshRegistryList<ISshKeyType>(static item => item.Name);
}
