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
[SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "Stub: every member throws until it is implemented.")]
public sealed class SshRegistry : ISshRegistry
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshRegistry"/> class.
	/// </summary>
	public SshRegistry() => throw new NotImplementedException();

	/// <inheritdoc/>
	public ISshRegistryList<ISshKeyExchangeAlgorithm> KeyExchanges => throw new NotImplementedException();

	/// <inheritdoc/>
	public ISshRegistryList<ISshPublicKeyAlgorithm> PublicKeyAlgorithms => throw new NotImplementedException();

	/// <inheritdoc/>
	public ISshRegistryList<ISshCipherAlgorithm> Ciphers => throw new NotImplementedException();

	/// <inheritdoc/>
	public ISshRegistryList<ISshMacAlgorithm> Macs => throw new NotImplementedException();

	/// <inheritdoc/>
	public ISshRegistryList<ISshCompressionAlgorithm> Compressions => throw new NotImplementedException();

	/// <inheritdoc/>
	public ISshRegistryList<ISshKeyType> KeyTypes => throw new NotImplementedException();
}
