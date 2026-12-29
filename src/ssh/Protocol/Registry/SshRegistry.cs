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
		: this(null)
	{
	}

	// The lists of a restricted registry refuse what the restriction does not allow, also when it is added later.
	internal SshRegistry(ISshRestriction? restriction)
	{
		Restriction = restriction;
		string? profile = restriction?.Name;
		KeyExchanges = new SshRegistryList<ISshKeyExchangeAlgorithm>(static item => item.Name, profile, restriction is null ? null : restriction.Narrow);
		PublicKeyAlgorithms = new SshRegistryList<ISshPublicKeyAlgorithm>(static item => item.Name, profile, restriction is null ? null : restriction.Narrow);
		Ciphers = new SshRegistryList<ISshCipherAlgorithm>(static item => item.Name, profile, restriction is null ? null : restriction.Narrow);
		Macs = new SshRegistryList<ISshMacAlgorithm>(static item => item.Name, profile, restriction is null ? null : restriction.Narrow);
		Compressions = new SshRegistryList<ISshCompressionAlgorithm>(static item => item.Name, profile, restriction is null ? null : restriction.Narrow);
		KeyTypes = new SshRegistryList<ISshKeyType>(static item => item.Name, profile, restriction is null ? null : restriction.Narrow);
	}

	/// <inheritdoc/>
	public ISshRestriction? Restriction { get; }

	/// <inheritdoc/>
	public ISshRegistryList<ISshKeyExchangeAlgorithm> KeyExchanges { get; }

	/// <inheritdoc/>
	public ISshRegistryList<ISshPublicKeyAlgorithm> PublicKeyAlgorithms { get; }

	/// <inheritdoc/>
	public ISshRegistryList<ISshCipherAlgorithm> Ciphers { get; }

	/// <inheritdoc/>
	public ISshRegistryList<ISshMacAlgorithm> Macs { get; }

	/// <inheritdoc/>
	public ISshRegistryList<ISshCompressionAlgorithm> Compressions { get; }

	/// <inheritdoc/>
	public ISshRegistryList<ISshKeyType> KeyTypes { get; }

	// Called once the lists are filled and ordered. Without a restriction it changes nothing.
	internal void Seal()
	{
		((SshRegistryList<ISshKeyExchangeAlgorithm>)KeyExchanges).Seal();
		((SshRegistryList<ISshPublicKeyAlgorithm>)PublicKeyAlgorithms).Seal();
		((SshRegistryList<ISshCipherAlgorithm>)Ciphers).Seal();
		((SshRegistryList<ISshMacAlgorithm>)Macs).Seal();
		((SshRegistryList<ISshCompressionAlgorithm>)Compressions).Seal();
		((SshRegistryList<ISshKeyType>)KeyTypes).Seal();
	}
}
