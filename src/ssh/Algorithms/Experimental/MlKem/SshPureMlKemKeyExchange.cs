// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Packets;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Experimental.MlKem;

/// <summary>Key exchange with ML-KEM alone: <c>mlkem512-sha256</c>, <c>mlkem768-sha256</c> and <c>mlkem1024-sha384</c>.</summary>
/// <remarks>
/// <para>
/// The client sends a new encapsulation key in every exchange; the server answers with the ciphertext under its signed
/// reply. The shared secret is the ML-KEM secret, encoded as a string in the exchange hash and in the key derivation.
/// Both sides ask the platform at every exchange and end it when it has no ML-KEM.
/// </para>
/// <para>
/// Specification: draft-harrison-sshm-mlkem-04 section 3.
/// </para>
/// </remarks>
internal sealed class SshPureMlKemKeyExchange : ISshKeyExchangeAlgorithm
{
	private const byte INIT = 30;
	private const byte REPLY = 31;

	private readonly MLKemAlgorithm _set;
	private readonly ISshPostQuantumPlatform _platform;

	private SshPureMlKemKeyExchange(Method method, ISshPostQuantumPlatform platform)
	{
		Name = method.Name;
		_set = method.Set;
		Hash = method.Hash;
		SecurityStrength = method.SecurityStrength;
		_platform = platform;
	}

	/// <summary>Gets what the three methods are, in the order they are added.</summary>
	public static IReadOnlyList<Method> Methods { get; } =
	[
		new(SshExperimentalAlgorithmNames.MLKEM1024_SHA384, MLKemAlgorithm.MLKem1024, SshSha2Hash.Sha384, 256),
		new(SshExperimentalAlgorithmNames.MLKEM768_SHA256, MLKemAlgorithm.MLKem768, SshSha2Hash.Sha256, 192),
		new(SshExperimentalAlgorithmNames.MLKEM512_SHA256, MLKemAlgorithm.MLKem512, SshSha2Hash.Sha256, 128),
	];

	public string Name { get; }

	public ISshHash Hash { get; }

	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

	public SshServerProof ServerProof => SshServerProof.HostSignature;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	public int SecurityStrength { get; }

	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
		[new(INIT, SentByServer: false, MaximumCount: 1), new(REPLY, SentByServer: true, MaximumCount: 1)];

	public static SshPureMlKemKeyExchange Create(Method method, ISshPostQuantumPlatform platform) => new(method, platform);

	// Every verb that adds a method registers this one factory, which makes the two registrations one item.
	public static Func<IServiceProvider, ISshKeyExchangeAlgorithm> FactoryOf(Method method) =>
		provider => Create(method, provider.GetRequiredService<ISshPostQuantumPlatform>());

	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		using MLKem key = NewKey();
		byte[] encapsulationKey = key.ExportEncapsulationKey();
		await context.SendAsync(new SshMessage(INIT, Strings(encapsulationKey)), cancellationToken).ConfigureAwait(false);

		ReadOnlyMemory<byte>[] reply = await ReceiveAsync(context, REPLY, 3, cancellationToken).ConfigureAwait(false);
		(ReadOnlyMemory<byte> hostKey, ReadOnlyMemory<byte> ciphertext, ReadOnlyMemory<byte> signature) = (reply[0], reply[1], reply[2]);
		byte[] secret = Decapsulate(key, ciphertext.Span);

		try
		{
			byte[] hash = new byte[Hash.HashLength];
			context.ComputeExchangeHash(Strings(hostKey, encapsulationKey, ciphertext), secret, hash);

			return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = hash, HostKeyBlob = hostKey, HostKeySignature = signature };
		}
		catch
		{
			CryptographicOperations.ZeroMemory(secret);

			throw;
		}
	}

	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ReadOnlyMemory<byte> encapsulationKey = (await ReceiveAsync(context, INIT, 1, cancellationToken).ConfigureAwait(false))[0];
		(byte[] ciphertext, byte[] secret) = Encapsulate(encapsulationKey.Span);

		try
		{
			byte[] hash = new byte[Hash.HashLength];
			context.ComputeExchangeHash(Strings(context.HostKeyBlob, encapsulationKey, ciphertext), secret, hash);
			ReadOnlyMemory<byte> signature = await context.SignExchangeHashAsync(hash, cancellationToken).ConfigureAwait(false);
			await context.SendAsync(new SshMessage(REPLY, Strings(context.HostKeyBlob, ciphertext, signature)), cancellationToken).ConfigureAwait(false);

			return new SshKeyExchangeResult { SharedSecret = secret, ExchangeHash = hash };
		}
		catch
		{
			CryptographicOperations.ZeroMemory(secret);

			throw;
		}
	}

	private static SshException Failed(string message, Exception? cause = null) =>
		new(message, cause) { DisconnectReason = SshDisconnectReason.KeyExchangeFailed };

	private static SshException Violation(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	// Every field of these messages is a string.
	private static byte[] Strings(params ReadOnlySpan<ReadOnlyMemory<byte>> values)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);

		foreach (ReadOnlyMemory<byte> value in values)
		{
			// Gap EXP-G10.
			writer.WriteString(value.Span);
		}

		return buffer.WrittenSpan.ToArray();
	}

	private static async ValueTask<ReadOnlyMemory<byte>[]> ReceiveAsync(
		ISshKeyExchangeContext context,
		byte number,
		int count,
		CancellationToken cancellationToken)
	{
		SshMessage message = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		if (message.Number != number)
		{
			throw Violation($"Message {number} of the key exchange was expected.");
		}

		SshDataReader reader = new(message.Body.Span);
		ReadOnlyMemory<byte>[] values = new ReadOnlyMemory<byte>[count];

		for (int index = 0; index < count; index++)
		{
			values[index] = reader.ReadString().ToArray();
		}

		return reader.Remaining == 0 ? values : throw Violation("A key exchange message has bytes after its last field.");
	}

	private MLKem NewKey()
	{
		if (!_platform.IsMlKemSupported)
		{
			throw Failed("The platform has no ML-KEM.");
		}

		try
		{
			return MLKem.GenerateKey(_set);
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			throw Failed("No ML-KEM key could be made.", exception);
		}
	}

	// The server's part. The length is checked here and the platform runs the key check of FIPS 203 section 7.2, both
	// before anything is encapsulated.
	private (byte[] Ciphertext, byte[] Secret) Encapsulate(ReadOnlySpan<byte> encapsulationKey)
	{
		if (!_platform.IsMlKemSupported)
		{
			throw Failed("The platform has no ML-KEM.");
		}

		if (encapsulationKey.Length != _set.EncapsulationKeySizeInBytes)
		{
			throw Failed("The encapsulation key of the client has another length.");
		}

		byte[] secret = new byte[_set.SharedSecretSizeInBytes];

		try
		{
			using MLKem key = MLKem.ImportEncapsulationKey(_set, encapsulationKey);
			byte[] ciphertext = new byte[_set.CiphertextSizeInBytes];
			key.Encapsulate(ciphertext, secret);

			return (ciphertext, secret);
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			CryptographicOperations.ZeroMemory(secret);

			throw Failed("The encapsulation key of the client was refused.", exception);
		}
	}

	// The client's part. A ciphertext for another key gives another secret and no error, so the host signature fails.
	private byte[] Decapsulate(MLKem key, ReadOnlySpan<byte> ciphertext)
	{
		if (ciphertext.Length != _set.CiphertextSizeInBytes)
		{
			throw Failed("The ciphertext of the server has another length.");
		}

		byte[] secret = new byte[_set.SharedSecretSizeInBytes];

		try
		{
			key.Decapsulate(ciphertext, secret);

			return secret;
		}
		catch (CryptographicException exception)
		{
			CryptographicOperations.ZeroMemory(secret);

			throw Failed("The ciphertext of the server was refused.", exception);
		}
	}

	/// <summary>One method: its name and what it is made of.</summary>
	internal sealed record Method(string Name, MLKemAlgorithm Set, ISshHash Hash, int SecurityStrength);
}
