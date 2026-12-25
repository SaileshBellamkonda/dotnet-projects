// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.HostKeys.Dns.Doubles;

/// <summary>A resolver with one answer, or one failure, that keeps the names it was asked.</summary>
internal sealed class TestResolver : ISshSshfpResolver
{
	private readonly SshSshfpAnswer _answer = new();
	private readonly Exception? _failure;

	public TestResolver(Exception failure) => _failure = failure;

	public TestResolver(params IReadOnlyList<SshSshfpRecord> records) => _answer = Answer(records);

	public TestResolver(bool dnssec, bool secure, params IReadOnlyList<SshSshfpRecord> records) =>
		_answer = new SshSshfpAnswer { Records = records, IsDnssecValidated = dnssec, IsTransportSecure = secure };

	public ConcurrentQueue<string> Asked { get; } = new();

	public ValueTask<SshSshfpAnswer> ResolveAsync(string hostName, CancellationToken cancellationToken = default)
	{
		Asked.Enqueue(hostName);

		return _failure is null ? ValueTask.FromResult(_answer) : ValueTask.FromException<SshSshfpAnswer>(_failure);
	}

	private static SshSshfpAnswer Answer(IReadOnlyList<SshSshfpRecord> records) =>
		new() { Records = records, IsDnssecValidated = true, IsTransportSecure = true };
}

/// <summary>A resolver that never answers and does not look at its token.</summary>
internal sealed class SilentResolver : ISshSshfpResolver
{
	public ValueTask<SshSshfpAnswer> ResolveAsync(string hostName, CancellationToken cancellationToken = default) =>
		new(new TaskCompletionSource<SshSshfpAnswer>().Task);
}

/// <summary>Records and keys made by the test.</summary>
internal static class TestRecords
{
	public const byte RSA_NUMBER = 1;
	public const byte DSS_NUMBER = 2;
	public const byte ECDSA_NUMBER = 3;
	public const byte SHA1_TYPE = 1;
	public const byte SHA256_TYPE = 2;

	/// <summary>The record of a key, or one that matches no key.</summary>
	public static SshSshfpRecord For(SshPublicKey key, byte algorithm = ECDSA_NUMBER, byte type = SHA256_TYPE, bool matching = true)
	{
#pragma warning disable CA5350 // Fingerprint type 1 of the record is SHA-1 by definition.
		byte[] digest = type == SHA1_TYPE ? SHA1.HashData(key.Blob.Span) : SHA256.HashData(key.Blob.Span);
#pragma warning restore CA5350

		if (!matching)
		{
			digest[0] ^= 0xFF;
		}

		return new SshSshfpRecord(algorithm, type, digest);
	}

	public static SshPublicKey EcdsaKey()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		ECPoint point = key.ExportParameters(includePrivateParameters: false).Q;
		byte[] blob = new PeerDataWriter()
			.WriteString("ecdsa-sha2-nistp256")
			.WriteString("nistp256")
			.WriteString([4, .. point.X!, .. point.Y!])
			.ToArray();

		return new SshPublicKey { KeyType = "ecdsa-sha2-nistp256", Blob = blob };
	}

	public static SshPublicKey RsaKey()
	{
		using RSA key = RSA.Create(2048);
		RSAParameters values = key.ExportParameters(includePrivateParameters: false);

		return Integers("ssh-rsa", values.Exponent!, values.Modulus!);
	}

	public static SshPublicKey DssKey()
	{
		using DSA key = DSA.Create(1024);
		DSAParameters values = key.ExportParameters(includePrivateParameters: false);

		return Integers("ssh-dss", values.P!, values.Q!, values.G!, values.Y!);
	}

	private static SshPublicKey Integers(string type, params IReadOnlyList<byte[]> values)
	{
		PeerDataWriter writer = new PeerDataWriter().WriteString(type);

		foreach (byte[] value in values)
		{
			writer.WriteMpint(new BigInteger(value, isUnsigned: true, isBigEndian: true));
		}

		return new SshPublicKey { KeyType = type, Blob = writer.ToArray() };
	}
}

/// <summary>A local source that knows one key, as a store with one entry does.</summary>
internal sealed class LocalEntry(SshPublicKey stored, bool revoked = false) : ISshHostKeyVerifier
{
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		bool same = context.HostKey.Blob.Span.SequenceEqual(stored.Blob.Span);
		SshHostKeyDecision decision = (same, revoked) switch
		{
			(true, true) => SshHostKeyDecision.Revoked,
			(true, false) => SshHostKeyDecision.Trusted,
			_ => SshHostKeyDecision.Changed,
		};

		return ValueTask.FromResult(new SshHostKeyVerification { Decision = decision });
	}
}

/// <summary>The accepting fallback for unknown keys.</summary>
internal sealed class AcceptingPolicy : ISshUnknownHostKeyPolicy
{
	public int Calls { get; private set; }

	public ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		Calls++;

		return ValueTask.FromResult(true);
	}
}

/// <summary>How a connection ended at the host key.</summary>
/// <param name="ClientFailure">What the connect threw, or <see langword="null"/> when the key was accepted.</param>
/// <param name="Reason">The disconnect reason the server received, or <see langword="null"/> when the key was accepted.</param>
/// <param name="Accepted">Whether the client went on to ask for a service.</param>
internal sealed record HostKeyOutcome(Exception? ClientFailure, SshDisconnectReason? Reason, bool Accepted);

/// <summary>The client library against a server on the protocol level.</summary>
internal static class HostKeyCheck
{
	private const string OWNER = "test";

	public static async Task<HostKeyOutcome> RunAsync(
		ISshSigner hostKey,
		ISshHostKeyVerifier verifier,
		CancellationToken cancellationToken,
		ISshUnknownHostKeyPolicy? unknownKeys = null)
	{
		InMemoryCarrierConnector connector = new();
		ServiceCollection serverServices = new();
		serverServices.AddSsh();
		ServiceCollection clientServices = new();
		clientServices.AddSshClient().ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, connector));
		await using ServiceProvider server = serverServices.BuildServiceProvider();
		await using ServiceProvider client = clientServices.BuildServiceProvider();

		Task<ISshConnection> connecting = client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.test",
				UserName = "alice",
				HostTrust = new SshHostTrust { Verifier = verifier, UnknownKeys = unknownKeys },
				Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(hostKey)] },
			},
			cancellationToken).AsTask();

		SshServerTransportOptions options = new() { Registry = server.GetRequiredService<ISshRegistry>(), HostKeys = [hostKey] };
		SshDisconnectReason? reason = null;
		bool accepted = false;

		try
		{
			await using SshTransport transport = await SshTransport.AcceptAsync(await connector.AcceptAsync(cancellationToken), options, cancellationToken);
			await transport.AcceptServiceAsync(cancellationToken);
			accepted = true;
		}
		catch (SshDisconnectedException end)
		{
			reason = end.Disconnect?.Reason;
		}

		// An accepted client is left waiting for authentication; closing the transport above ends it.
		await ((Task)connecting).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		return new HostKeyOutcome(accepted ? null : connecting.Exception?.InnerException, reason, accepted);
	}
}
