// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

namespace GoldBull.Ssh.Authentication.Kem.Doubles;

/// <summary>An ML-KEM key of a test: the class library's key, its blob and the confirmation value it gives.</summary>
internal sealed class KemKey : IDisposable
{
	private readonly MLKem _key;

	private KemKey(MLKem key, int size)
	{
		_key = key;
		Size = size;
	}

	public int Size { get; }

	public string Algorithm => $"ssh-mlkem-{Size}-hmac-sha256";

	public string Format => $"ssh-mlkem-{Size}";

	public byte[] EncapsulationKey => _key.ExportEncapsulationKey();

	public byte[] Blob => BlobOf(Format, EncapsulationKey);

	public int CiphertextLength => _key.Algorithm.CiphertextSizeInBytes;

	public static KemKey Generate(int size = 768) => new(MLKem.GenerateKey(Of(size)), size);

	public static byte[] BlobOf(string format, byte[] key) => new PeerDataWriter().WriteString(format).WriteString(key).ToArray();

	/// <summary>Makes the library's key from the same private key, which it then owns.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns what it is given.")]
	public SshKemPrivateKey ToLibraryKey() => new(MLKem.ImportDecapsulationKey(_key.Algorithm, _key.ExportDecapsulationKey()));

	public byte[] Decapsulate(byte[] ciphertext) => _key.Decapsulate(ciphertext);

	public void Dispose() => _key.Dispose();

	private static MLKemAlgorithm Of(int size) => size switch
	{
		512 => MLKemAlgorithm.MLKem512,
		768 => MLKemAlgorithm.MLKem768,
		_ => MLKemAlgorithm.MLKem1024,
	};
}

/// <summary>A client key held by the test, which keeps the buffer the secret is written into.</summary>
internal sealed class WatchedKemKey(KemKey key) : ISshKemPrivateKey
{
	public SshPublicKey PublicKey => new() { KeyType = key.Format, Blob = key.Blob };

	public string Algorithm => key.Algorithm;

	public Memory<byte> Secret { get; private set; }

	public ValueTask DecapsulateAsync(ReadOnlyMemory<byte> ciphertext, Memory<byte> sharedSecret, CancellationToken cancellationToken = default)
	{
		key.Decapsulate(ciphertext.ToArray()).CopyTo(sharedSecret);
		Secret = sharedSecret;

		return ValueTask.CompletedTask;
	}

	public void Dispose()
	{
	}
}

/// <summary>The server's encapsulation, which counts and keeps the buffers it was given.</summary>
internal sealed class CountingKemProvider : ISshKemProvider
{
	private int _count;

	public int Count => Volatile.Read(ref _count);

	public bool IsSupported => Supported && MLKem.IsSupported;

	/// <summary>Gets whether it says that it can encapsulate.</summary>
	public bool Supported { get; init; } = true;

	/// <summary>Gets whether it writes what it is asked for, which a faulty provider does not.</summary>
	public bool Writes { get; init; } = true;

	/// <summary>Gets the secret buffers of the server, in the order they were filled.</summary>
	public ConcurrentQueue<Memory<byte>> Secrets { get; } = new();

	public ValueTask EncapsulateAsync(
		string algorithm,
		ReadOnlyMemory<byte> encapsulationKey,
		Memory<byte> ciphertext,
		Memory<byte> sharedSecret,
		CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _count);

		if (!Writes)
		{
			Secrets.Enqueue(sharedSecret);

			return ValueTask.CompletedTask;
		}

		MLKemAlgorithm set = algorithm.Contains("-512-", StringComparison.Ordinal) ? MLKemAlgorithm.MLKem512
			: algorithm.Contains("-768-", StringComparison.Ordinal) ? MLKemAlgorithm.MLKem768
			: MLKemAlgorithm.MLKem1024;
		using MLKem key = MLKem.ImportEncapsulationKey(set, encapsulationKey.Span);
		key.Encapsulate(ciphertext.Span, sharedSecret.Span);
		Secrets.Enqueue(sharedSecret);

		return ValueTask.CompletedTask;
	}
}

/// <summary>Accepts the public keys a test authorizes, and lets the test take one away.</summary>
internal sealed class AuthorizedKeys : ISshPublicKeyVerifier
{
	private readonly ConcurrentDictionary<string, bool> _blobs = new();

	/// <summary>Gets or sets the restrictions every accepted key has.</summary>
	public IReadOnlyList<SshAuthorizedKeyOption> Options { get; set; } = [];

	/// <summary>Gets what it was asked, in order.</summary>
	public ConcurrentQueue<(string User, string Algorithm, string KeyType, string Key, bool IsQuery)> Asked { get; } = new();

	public void Add(byte[] blob) => _blobs[Convert.ToHexString(blob)] = true;

	public void Remove(byte[] blob) => _blobs.TryRemove(Convert.ToHexString(blob), out _);

	public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
	{
		string key = Convert.ToHexString(attempt.PublicKey.Blob.Span);
		Asked.Enqueue((attempt.UserName, attempt.Algorithm, attempt.PublicKey.KeyType, key, attempt.IsQuery));

		return ValueTask.FromResult(new SshPublicKeyVerification { Accepted = _blobs.ContainsKey(key), Options = Options });
	}
}

/// <summary>An authorized keys store with one key of one user.</summary>
internal sealed class OneKeyStore(string userName, SshAuthorizedKey entry) : ISshAuthorizedKeyStore
{
	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string name, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>(name == userName ? [entry] : []);

	public ValueTask AddAsync(string name, SshAuthorizedKey key, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> RemoveAsync(string name, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}

/// <summary>Allows everything and keeps the users whose login it was asked about.</summary>
internal sealed class RecordingAuthorization : ISshAuthorizationPolicy
{
	public ConcurrentQueue<SshAuthenticatedUser> Logins { get; } = new();

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
	{
		if (request.Kind == SshAuthorizationKind.Login)
		{
			Logins.Enqueue(request.User);
		}

		return ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}
}

/// <summary>The context of a server that does not answer the question about public keys.</summary>
internal sealed class SilentContext : ISshServerAuthenticationContext
{
	public string UserName => KemWire.USER;

	public string ServiceName => KemWire.SERVICE;

	public ReadOnlyMemory<byte> SessionId => new byte[32];

	public SshTransportProtections Protection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

	public ReadOnlyMemory<byte> RequestFields => default;

	public EndPoint? RemoteEndPoint => null;

	public IDisposable? KeyExchangeState => null;

	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

/// <summary>Accepts one password and counts how often one was offered.</summary>
internal sealed class CountingPassword : ISshPasswordVerifier
{
	public const string PASSWORD = "correct-horse";

	private int _attempts;

	public int Attempts => Volatile.Read(ref _attempts);

	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _attempts);

		return ValueTask.FromResult(new SshPasswordVerification
		{
			Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
		});
	}

	public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
}

/// <summary>A password method as a consumer would supply one (RFC 4252 section 8).</summary>
internal sealed class PasswordMethod : ISshClientAuthenticationMethod
{
	public string Name => "password";

	public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

	public IReadOnlyList<SshMessageDeclaration> Messages => [];

	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		await context.SendRequestAsync(new PeerDataWriter().WriteBoolean(false).WriteString(CountingPassword.PASSWORD).ToArray(), cancellationToken);
		await context.ReceiveAsync(cancellationToken);
	}
}

/// <summary>A listener of the server library over the carriers of a connector.</summary>
internal sealed class ConnectorListener(InMemoryCarrierConnector connector) : ISshServerListenerFactory, ISshServerListener
{
	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default) =>
		await connector.AcceptAsync(cancellationToken).ConfigureAwait(false);

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>The wire forms of <c>publickey-kem</c> (kemauth sections 4.1 and 4.2).</summary>
internal static class KemWire
{
	public const string USER = "alice";
	public const string SERVICE = "ssh-connection";
	public const string METHOD = "publickey-kem";
	public const byte CHALLENGE = 60;
	public const byte RESPONSE = 61;

	public static byte[] Fields(string algorithm, byte[] blob) => new PeerDataWriter().WriteString(algorithm).WriteString(blob).ToArray();

	public static SshMessage Request(string algorithm, byte[] blob, byte[]? extra = null) => SshAuthenticationMessages.Request(new SshAuthenticationRequest
	{
		UserName = USER,
		ServiceName = SERVICE,
		MethodName = METHOD,
		MethodFields = extra is null ? Fields(algorithm, blob) : [.. Fields(algorithm, blob), .. extra],
	});

	public static SshMessage Challenge(string algorithm, byte[] blob, byte[] ciphertext, params byte[] extra) =>
		new(CHALLENGE, (byte[])[.. new PeerDataWriter().WriteString(algorithm).WriteString(blob).WriteString(ciphertext).ToArray(), .. extra]);

	public static SshMessage Response(byte[] value, params byte[] extra) =>
		new(RESPONSE, (byte[])[.. new PeerDataWriter().WriteString(value).ToArray(), .. extra]);

	/// <summary>Computes <c>ca</c> (kemauth sections 4.2 and 5.3).</summary>
	public static byte[] Confirm(byte[] secret, ReadOnlyMemory<byte> sessionId, string algorithm, byte[] blob, byte[] ciphertext)
	{
		byte[] input = new PeerDataWriter()
			.WriteRaw(Encoding.ASCII.GetBytes("ssh-publickey-kem-client-auth"))
			.WriteString(sessionId.ToArray())
			.WriteByte(50)
			.WriteString(USER)
			.WriteString(SERVICE)
			.WriteString(METHOD)
			.WriteString(algorithm)
			.WriteString(blob)
			.WriteByte(CHALLENGE)
			.WriteString(algorithm)
			.WriteString(blob)
			.WriteString(ciphertext)
			.WriteByte(RESPONSE)
			.ToArray();

		return HMACSHA256.HashData(secret, input);
	}
}
