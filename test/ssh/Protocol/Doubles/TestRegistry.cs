// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// The algorithms of a test. <see cref="Default"/> holds one toy algorithm of each category, under private names, so
/// that a scripted peer can finish a key exchange and then go on in clear.
/// </summary>
internal sealed class TestRegistry : ISshRegistry
{
	public const string KEY_EXCHANGE = "toy-kex@goldbull.test";
	public const string HOST_KEY = "toy-sig@goldbull.test";
	public const string CIPHER = "plain@goldbull.test";
	public const string MAC = "sequence-mac@goldbull.test";
	public const string NO_COMPRESSION = "none";

	public ISshRegistryList<ISshKeyExchangeAlgorithm> KeyExchanges { get; } = new TestRegistryList<ISshKeyExchangeAlgorithm>(static item => item.Name);

	public ISshRegistryList<ISshPublicKeyAlgorithm> PublicKeyAlgorithms { get; } = new TestRegistryList<ISshPublicKeyAlgorithm>(static item => item.Name);

	public ISshRegistryList<ISshCipherAlgorithm> Ciphers { get; } = new TestRegistryList<ISshCipherAlgorithm>(static item => item.Name);

	public ISshRegistryList<ISshMacAlgorithm> Macs { get; } = new TestRegistryList<ISshMacAlgorithm>(static item => item.Name);

	public ISshRegistryList<ISshCompressionAlgorithm> Compressions { get; } = new TestRegistryList<ISshCompressionAlgorithm>(static item => item.Name);

	public ISshRegistryList<ISshKeyType> KeyTypes { get; } = new TestRegistryList<ISshKeyType>(static item => item.Name);

	public static TestRegistry Default(CryptoLog? log = null)
	{
		TestRegistry registry = new();
		registry.KeyExchanges.Add(new ToyKeyExchange(KEY_EXCHANGE));
		registry.PublicKeyAlgorithms.Add(new ToyPublicKeyAlgorithm(HOST_KEY));
		registry.Ciphers.Add(new PlainCipher(CIPHER) { Log = log });
		registry.Macs.Add(new SequenceMac(MAC) { Log = log });
		registry.Compressions.Add(new CopyCompression(NO_COMPRESSION) { Log = log });

		return registry;
	}
}
