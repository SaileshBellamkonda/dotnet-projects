// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;

using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

namespace GoldBull.Ssh.Algorithms.Experimental.Doubles;

/// <summary>Keys made for one test.</summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns what it is given.")]
internal static class TestKeys
{
	public static SshEcdsaPrivateKey Ecdsa() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	public static SshEcdsaPrivateKey Ecdsa384() => new(ECDsa.Create(ECCurve.NamedCurves.nistP384));
}

/// <summary>A platform that says it has neither algorithm.</summary>
internal sealed class NoPostQuantum : ISshPostQuantumPlatform
{
	public bool IsMlDsaSupported => false;

	public bool IsMlKemSupported => false;

	public bool VerifyMlDsa(MLDsa publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> context) =>
		throw new InvalidOperationException("The platform has no ML-DSA.");
}

/// <summary>The platform, which counts how often it was asked to verify.</summary>
internal sealed class CountingPlatform : ISshPostQuantumPlatform
{
	private int _verifications;

	public int Verifications => Volatile.Read(ref _verifications);

	public bool IsMlDsaSupported => MLDsa.IsSupported;

	public bool IsMlKemSupported => MLKem.IsSupported;

	public bool VerifyMlDsa(MLDsa publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> context)
	{
		Interlocked.Increment(ref _verifications);

		return publicKey.VerifyData(data, signature, context);
	}
}

/// <summary>The platform, whose support a test can take away.</summary>
internal sealed class SwitchedPlatform : ISshPostQuantumPlatform
{
	public bool Supported { get; set; } = true;

	public bool IsMlDsaSupported => Supported && MLDsa.IsSupported;

	public bool IsMlKemSupported => Supported && MLKem.IsSupported;

	public bool VerifyMlDsa(MLDsa publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> context) =>
		publicKey.VerifyData(data, signature, context);
}

/// <summary>A signer that keeps the signatures it made.</summary>
internal sealed class RecordingSigner(ISshSigner inner) : ISshSigner
{
	public ConcurrentQueue<byte[]> Signatures { get; } = new();

	public SshPublicKey PublicKey => inner.PublicKey;

	public IReadOnlyList<string> Algorithms => inner.Algorithms;

	public async ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		ReadOnlyMemory<byte> signature = await inner.SignAsync(algorithm, data, cancellationToken).ConfigureAwait(false);
		Signatures.Enqueue(signature.ToArray());

		return signature;
	}
}

/// <summary>Accepts one public key blob for any user.</summary>
internal sealed class OneKey(ReadOnlyMemory<byte> blob) : ISshPublicKeyVerifier
{
	public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPublicKeyVerification { Accepted = attempt.PublicKey.Blob.Span.SequenceEqual(blob.Span) });
}

/// <summary>An audit sink that keeps every event.</summary>
internal sealed class MemorySink : ISshAuditSink
{
	public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		Events.Enqueue(auditEvent);

		return ValueTask.CompletedTask;
	}
}

/// <summary>Trusts every host key.</summary>
internal sealed class TrustingVerifier : ISshHostKeyVerifier
{
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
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

/// <summary>Accepts every unknown host key, as a policy could.</summary>
internal sealed class AcceptingUnknownKeys : ISshUnknownHostKeyPolicy
{
	public ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);
}

/// <summary>A known-hosts store that trusts the given keys for the test host.</summary>
internal sealed class FixedHosts(params SshPublicKey[] keys) : ISshKnownHostStore
{
	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshKnownHost>>(
			hostName == Wire.HOST
				? [.. keys.Select(key => new SshKnownHost { HostName = hostName, Port = port, Key = key, Kind = SshKnownHostKind.Trusted })]
				: []);

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
}

/// <summary>Wire forms the tests share.</summary>
internal static class Wire
{
	public const string HOST = "server.example";

	public static byte[] String(ReadOnlySpan<byte> value) => new PeerDataWriter().WriteString(value.ToArray()).ToArray();

	public static byte[] Blob(string type, byte[] value) => new PeerDataWriter().WriteString(type).WriteString(value).ToArray();

	/// <summary>Reads the value of a blob of two strings and checks its name.</summary>
	public static byte[] Value(ReadOnlyMemory<byte> blob, string name)
	{
		PeerDataReader reader = new(blob);
		Assert.Equal(name, reader.ReadText());
		byte[] value = reader.ReadString().ToArray();
		Assert.Equal(0, reader.Remaining);

		return value;
	}

	/// <summary>Writes an mpint of an unsigned number in the fixed size the class library wants.</summary>
	public static byte[] Fixed(ReadOnlySpan<byte> number, int size)
	{
		ReadOnlySpan<byte> digits = number.TrimStart((byte)0);
		byte[] fixedForm = new byte[size];
		digits.CopyTo(fixedForm.AsSpan(size - digits.Length));

		return fixedForm;
	}
}
