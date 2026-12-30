// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary><c>ssh-ed25519</c> with the values of RFC 8032 section 7.1 and the private key of RFC 8410 section 10.3.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Ed25519Tests : IDisposable
{
	private const string Name = "ssh-ed25519";

	// RFC 8032 section 7.1, test 2.
	private static readonly byte[] _seed = Convert.FromHexString("4ccd089b28ff96da9db6c346ec114e0f5b8a319f35aba624da8cf6ed4fb8a6fb");
	private static readonly byte[] _publicKey = Convert.FromHexString("3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c");
	private static readonly byte[] _message = [0x72];
	private static readonly byte[] _signature = Convert.FromHexString(
		"92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da"
		+ "085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00");

	// RFC 8410 section 10.3.
	private const string PEM = "-----BEGIN PRIVATE KEY-----\nMC4CAQAwBQYDK2VwBCIEINTuctv5E1hK1bbY8fdp+K06/nwoy/HU++CXqI9EdVhC\n-----END PRIVATE KEY-----\n";

	private readonly ServiceProvider _provider = AlgorithmHost.Create();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private ISshKeyType KeyType => AlgorithmHost.Registry(_provider).KeyTypes.TryGet(Name, out ISshKeyType? type)
		? type
		: throw new InvalidOperationException("Not registered.");

	private ISshPublicKeyAlgorithm Algorithm => AlgorithmHost.Registry(_provider).PublicKeyAlgorithms.TryGet(Name, out ISshPublicKeyAlgorithm? algorithm)
		? algorithm
		: throw new InvalidOperationException("Not registered.");

	public void Dispose() => _provider.Dispose();

	[Fact]
	public async Task Signing_GivesTheKnownSignature()
	{
		using ISshPrivateKey key = KeyType.ImportAgentPrivateKey(AgentFields(_publicKey, _seed, _publicKey), out _);

		ReadOnlyMemory<byte> signature = await key.SignAsync(Name, _message, Token);

		Assert.Equal(Blob(_publicKey), key.PublicKey.Blob.ToArray());
		Assert.Equal(Blob(_signature), signature.ToArray());
		Assert.True(Algorithm.Verify(key.PublicKey, _message, signature.Span));
	}

	[Theory]
	[InlineData("message")]
	[InlineData("signature")]
	[InlineData("short")]
	[InlineData("long")]
	[InlineData("name")]
	[InlineData("trailing")]
	[InlineData("public key")]
	public void Verify_OfAnythingElse_Fails(string what)
	{
		byte[] message = what == "message" ? [0x73] : _message;
		byte[] value = what switch
		{
			"signature" => [(byte)(_signature[0] ^ 1), .. _signature[1..]],
			"short" => _signature[1..],
			"long" => [.. _signature, 0],
			_ => _signature,
		};
		byte[] signature = what switch
		{
			"name" => new PeerDataWriter().WriteString("ssh-ed448").WriteString(value).ToArray(),
			"trailing" => [.. Blob(value), 0],
			_ => Blob(value),
		};
		byte[] publicKey = what == "public key" ? _publicKey[1..] : _publicKey;

		Assert.False(Algorithm.Verify(new SshPublicKey { KeyType = Name, Blob = Blob(publicKey) }, message, signature));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(31)]
	[InlineData(33)]
	public void PublicKey_OfAnotherLength_IsNotValid(int length) => Assert.False(KeyType.IsValidPublicKey(Blob(new byte[length])));

	[Fact]
	public void PublicKey_OfTheVector_IsValid() => Assert.True(KeyType.IsValidPublicKey(Blob(_publicKey)));

	[Fact]
	public void AgentFields_WhosePublicKeyIsNotThatOfTheSeed_AreRefused()
	{
		byte[] other = [.. _publicKey];
		other[0] ^= 1;

		SshKeyException failure = Assert.Throws<SshKeyException>(() => KeyType.ImportAgentPrivateKey(AgentFields(other, _seed, other), out _));

		Assert.Equal(SshKeyFailure.Malformed, failure.Failure);
	}

	[Fact]
	public void AgentFields_RoundTrip()
	{
		using ISshPrivateKey key = SshEd25519KeyType.Generate();
		byte[] fields = [.. key.ExportAgentPrivateKey().ToArray(), 1, 2];

		using ISshPrivateKey read = KeyType.ImportAgentPrivateKey(fields, out int count);

		Assert.Equal(fields.Length - 2, count);
		Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
	}

	[Fact]
	public void KeyFile_OfTheRfc_IsRead()
	{
		using ISshPrivateKey key = SshPrivateKeyFile.Parse(PEM, AlgorithmHost.Registry(_provider));

		// RFC 8410 section 10.1.
		Assert.Equal(Blob(Convert.FromBase64String("Gb9ECWmEzf6FQbrBZ9w7lshQhqowtrbLDFw4rXAxZuE=")), key.PublicKey.Blob.ToArray());
	}

	[Theory]
	[InlineData("")]
	[InlineData("correct horse")]
	public void KeyFile_RoundTrip(string passphrase)
	{
		ArgumentNullException.ThrowIfNull(passphrase);
		using ISshPrivateKey key = SshEd25519KeyType.Generate();
		SshPrivateKeyWriteOptions options = new() { Passphrase = passphrase.ToCharArray(), Unencrypted = passphrase.Length == 0, Iterations = 10_000 };

		string file = SshPrivateKeyFile.Write(key, options);
		using ISshPrivateKey read = SshPrivateKeyFile.Parse(file, AlgorithmHost.Registry(_provider), passphrase);

		Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
	}

	[Theory]
	[InlineData("302E020100300506032B657004220420")]
	[InlineData("3000")]
	[InlineData("00")]
	public void Pkcs8_ThatIsDamaged_IsRefusedAsMalformed(string hex)
	{
		SshKeyException failure = Assert.Throws<SshKeyException>(() => KeyType.ImportPkcs8PrivateKey(Convert.FromHexString(hex)));

		Assert.Equal(SshKeyFailure.Malformed, failure.Failure);
	}

	[Fact]
	public async Task Key_SignsForItsOwnAlgorithmOnly_AndNotAfterDisposal()
	{
		ISshPrivateKey key = SshEd25519KeyType.Generate();

		await Assert.ThrowsAsync<SshKeyException>(async () => await key.SignAsync("ssh-rsa", Encoding.ASCII.GetBytes("x"), Token));
		key.Dispose();
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await key.SignAsync(Name, _message, Token));
	}

	private static byte[] Blob(byte[] value) => new PeerDataWriter().WriteString(Name).WriteString(value).ToArray();

	private static byte[] AgentFields(byte[] publicKey, byte[] seed, byte[] second) =>
		new PeerDataWriter().WriteString(publicKey).WriteString([.. seed, .. second]).ToArray();
}
