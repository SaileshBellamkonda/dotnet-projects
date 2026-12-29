// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Channels;

using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.HostKeys.Rotation.Doubles;

/// <summary>A host key with the class library's key behind it, so that a test can check what it signed.</summary>
internal sealed class TestKey : IDisposable
{
	private readonly ECDsa? _ecdsa;
	private readonly RSA? _rsa;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns what it is given.")]
	private TestKey(ECDsa? ecdsa, RSA? rsa)
	{
		_ecdsa = ecdsa;
		_rsa = rsa;
		Key = ecdsa is not null ? new SshEcdsaPrivateKey(ecdsa) : new SshRsaPrivateKey(rsa!);
	}

	public ISshPrivateKey Key { get; }

	public byte[] Blob => Key.PublicKey.Blob.ToArray();

	public static TestKey Ecdsa(int size = 256) => new(ECDsa.Create(size == 256 ? ECCurve.NamedCurves.nistP256 : ECCurve.NamedCurves.nistP384), null);

	public static TestKey Rsa() => new(null, RSA.Create(2048));

	/// <summary>The same RSA key as a signer that also signs with SHA-1, for a server that still offers <c>ssh-rsa</c>.</summary>
	public ISshSigner WithSha1() => new Sha1Signer(Key, _rsa!);

	/// <summary>Verifies an SSH signature of this key with the class library, and says which algorithm it names.</summary>
	public bool Verify(byte[] data, ReadOnlyMemory<byte> signature, out string algorithm)
	{
		PeerDataReader reader = new(signature);
		algorithm = reader.ReadText();
		ReadOnlyMemory<byte> value = reader.ReadString();

		if (_rsa is not null)
		{
			HashAlgorithmName hash = algorithm switch
			{
				"rsa-sha2-256" => HashAlgorithmName.SHA256,
				"rsa-sha2-512" => HashAlgorithmName.SHA512,
				_ => HashAlgorithmName.SHA1,
			};

			return _rsa.VerifyData(data, value.Span, hash, RSASignaturePadding.Pkcs1);
		}

		int size = (_ecdsa!.KeySize + 7) / 8;
		PeerDataReader numbers = new(value);
		byte[] fixedForm = new byte[size * 2];
		Right(numbers.ReadString().Span, fixedForm.AsSpan(0, size));
		Right(numbers.ReadString().Span, fixedForm.AsSpan(size));

		return _ecdsa.VerifyData(data, fixedForm, size == 32 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA384);
	}

	public void Dispose() => Key.Dispose();

	private static void Right(ReadOnlySpan<byte> number, Span<byte> destination)
	{
		ReadOnlySpan<byte> digits = number.TrimStart((byte)0);
		digits.CopyTo(destination[^digits.Length..]);
	}

	private sealed class Sha1Signer(ISshSigner inner, RSA key) : ISshSigner
	{
		public SshPublicKey PublicKey => inner.PublicKey;

		public IReadOnlyList<string> Algorithms { get; } = [.. inner.Algorithms, "ssh-rsa"];

		[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The case needs a server that offers ssh-rsa.")]
		public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			algorithm == "ssh-rsa"
				? ValueTask.FromResult<ReadOnlyMemory<byte>>(new PeerDataWriter()
					.WriteString(algorithm)
					.WriteString(key.SignData(data.Span.ToArray(), HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1))
					.ToArray())
				: inner.SignAsync(algorithm, data, cancellationToken);
	}
}

/// <summary>A known-hosts store in memory that says when it is changed.</summary>
internal sealed class RotationStore(params SshKnownHost[] entries) : ISshKnownHostStore
{
	private readonly Lock _gate = new();
	private readonly List<SshKnownHost> _entries = [.. entries];
	private readonly Channel<SshKnownHost> _added = Channel.CreateUnbounded<SshKnownHost>();
	private readonly Channel<SshKnownHost> _removed = Channel.CreateUnbounded<SshKnownHost>();

	/// <summary>Gets a value that indicates whether adding fails, as on a read-only file.</summary>
	public bool FailsToAdd { get; init; }

	public ChannelReader<SshKnownHost> Added => _added.Reader;

	public ChannelReader<SshKnownHost> Removed => _removed.Reader;

	public bool Holds(byte[] blob)
	{
		lock (_gate)
		{
			return _entries.Exists(entry => entry.Key.Blob.Span.SequenceEqual(blob));
		}
	}

	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			return ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([.. _entries.Where(entry => entry.HostName == hostName && entry.Port == port)]);
		}
	}

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default)
	{
		if (FailsToAdd)
		{
			_added.Writer.TryWrite(entry);

			throw new IOException("The known hosts file is read only.");
		}

		lock (_gate)
		{
			_entries.Add(entry);
		}

		_added.Writer.TryWrite(entry);

		return ValueTask.CompletedTask;
	}

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default)
	{
		bool removed;

		lock (_gate)
		{
			removed = _entries.RemoveAll(candidate => candidate.Key.Blob.Span.SequenceEqual(entry.Key.Blob.Span)) > 0;
		}

		if (removed)
		{
			_removed.Writer.TryWrite(entry);
		}

		return ValueTask.FromResult(removed);
	}

	public async ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default)
	{
		bool removed = await RemoveAsync(current, cancellationToken).ConfigureAwait(false);

		if (removed)
		{
			await AddAsync(replacement, cancellationToken).ConfigureAwait(false);
		}

		return removed;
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

/// <summary>A signer that counts its signatures.</summary>
internal sealed class CountingSigner(ISshSigner inner) : ISshSigner
{
	private int _signatures;

	public int Signatures => Volatile.Read(ref _signatures);

	public SshPublicKey PublicKey => inner.PublicKey;

	public IReadOnlyList<string> Algorithms => inner.Algorithms;

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _signatures);

		return inner.SignAsync(algorithm, data, cancellationToken);
	}
}

/// <summary>A password method as a consumer would supply one (RFC 4252 section 8).</summary>
internal sealed class PasswordMethod(string password) : ISshClientAuthenticationMethod
{
	public string Name => "password";

	public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

	public IReadOnlyList<SshMessageDeclaration> Messages => [];

	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		await context.SendRequestAsync(new PeerDataWriter().WriteBoolean(false).WriteString(password).ToArray(), cancellationToken);
		await context.ReceiveAsync(cancellationToken);
	}
}

/// <summary>A client's announcement of the standard names (hostkey-update section 2.4).</summary>
internal sealed class HostKeysAnnouncement : ISshExtension
{
	public string Name => "hostkeys";

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => "0"u8.ToArray();
}

/// <summary>A handler of one global request name that records what arrives and answers as the test says.</summary>
internal sealed class RecordedRequests(string name, ChannelWriter<SshRequest> seen, Func<SshRequest, ValueTask<SshRequestReply>> answer) : ISshGlobalRequestHandler
{
	public string RequestName => name;

	public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
	{
		byte[] data = request.Data.ToArray();
		seen.TryWrite(request with { Data = data });

		return await answer(request with { Data = data }).ConfigureAwait(false);
	}
}

/// <summary>Trusts every host key.</summary>
internal sealed class TrustingVerifier : ISshHostKeyVerifier
{
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
}

/// <summary>Accepts a key the verifier does not know and records it, as trust on first use does.</summary>
internal sealed class TrustOnFirstUse(ISshKnownHostStore store) : ISshUnknownHostKeyPolicy
{
	public async ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		await store.AddAsync(
			new SshKnownHost { HostName = context.HostName, Port = context.Port, Key = context.HostKey, Kind = SshKnownHostKind.Trusted },
			cancellationToken).ConfigureAwait(false);

		return true;
	}
}

/// <summary>A hook of both sides that fails where the test says, or answers a request name that rotation answers too.</summary>
internal sealed class FailingHook(string stage) : ISshClientConnectionHook, ISshServerConnectionHook, ISshConnectionHookSession
{
	private int _asked;

	public int Asked => Volatile.Read(ref _asked);

	public IReadOnlyList<ISshGlobalRequestHandler> GlobalRequestHandlers => stage switch
	{
		"handlers" => throw new InvalidOperationException("No handlers."),
		// One name rotation answers on a server, and one it answers on a client.
		"duplicate" => [Answering(RotationWire.PROOF), Answering(RotationWire.ADVERTISEMENT)],
		_ => [],
	};

	public ISshConnectionHookSession? Attach(SshClientConnectionSetup setup) => Attach();

	public ISshConnectionHookSession? Attach(SshServerConnectionSetup setup) => Attach();

	public ValueTask StartedAsync(ISshConnection connection, CancellationToken cancellationToken) =>
		stage == "started" ? throw new InvalidOperationException("Not started.") : ValueTask.CompletedTask;

	private static RecordedRequests Answering(string name) => new(
		name,
		Channel.CreateUnbounded<SshRequest>().Writer,
		static _ => ValueTask.FromResult(new SshRequestReply(false, default)));

	private FailingHook Attach()
	{
		Interlocked.Increment(ref _asked);

		return stage == "attach" ? throw new InvalidOperationException("Not attached.") : this;
	}
}

/// <summary>Gives every category the same logger.</summary>
internal sealed class SingleLoggerFactory(ILogger logger) : ILoggerFactory
{
	public ILogger CreateLogger(string categoryName) => logger;

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public void Dispose()
	{
	}
}

/// <summary>The wire forms of the rotation requests (hostkey-update section 2).</summary>
internal static class RotationWire
{
	public const string ADVERTISEMENT = "hostkeys";
	public const string PROOF = "hostkeys-prove";
	public const string PROOF_SIGNED = "hostkeys-prove-0";
	public const string VENDOR_ADVERTISEMENT = "hostkeys-00@openssh.com";
	public const string VENDOR_PROOF = "hostkeys-prove-00@openssh.com";

	/// <summary>A list of strings, as both requests and the success answer carry them.</summary>
	public static byte[] Strings(params IEnumerable<byte[]> values)
	{
		PeerDataWriter writer = new();

		foreach (byte[] value in values)
		{
			writer.WriteString(value);
		}

		return writer.ToArray();
	}

	public static List<byte[]> ParseStrings(ReadOnlyMemory<byte> data)
	{
		List<byte[]> values = [];

		for (int offset = 0; offset < data.Length;)
		{
			int length = BinaryPrimitives.ReadInt32BigEndian(data.Span[offset..]);
			values.Add(data.Slice(offset + sizeof(int), length).ToArray());
			offset += sizeof(int) + length;
		}

		return values;
	}

	public static byte[] Preimage(string signedName, ReadOnlyMemory<byte> sessionId, byte[] blob) =>
		new PeerDataWriter().WriteString(signedName).WriteString(sessionId.ToArray()).WriteString(blob).ToArray();

	/// <summary>Signs a proof for each key, in the order given.</summary>
	public static async Task<List<byte[]>> SignAsync(
		string signedName,
		ReadOnlyMemory<byte> sessionId,
		IEnumerable<TestKey> keys,
		CancellationToken cancellationToken)
	{
		List<byte[]> signatures = [];

		foreach (TestKey key in keys)
		{
			string algorithm = key.Key.PublicKey.KeyType == "ssh-rsa" ? "rsa-sha2-512" : key.Key.PublicKey.KeyType;
			ReadOnlyMemory<byte> signature = await key.Key.SignAsync(algorithm, Preimage(signedName, sessionId, key.Blob), cancellationToken).ConfigureAwait(false);
			signatures.Add(signature.ToArray());
		}

		return signatures;
	}
}
