// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH004 // The AES-GCM draft names are experimental.

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Profiles.Cnsa.Doubles;

/// <summary>Registrations with the profile, two transports between them, and the KEXINIT of a scripted peer.</summary>
internal static class CnsaHost
{
	public const string OWNER = "test";
	public const string AEAD = "AEAD_AES_256_GCM";
	public const string PRIVATE_GCM = "aes256-gcm@openssh.com";

	public static ServiceProvider Create(Action<ISshAlgorithmsBuilder>? algorithms = null, bool profile = true)
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		if (profile)
		{
			builder.UseCnsaProfile(OWNER);
		}

		if (algorithms is not null)
		{
			builder.ConfigureAlgorithms(algorithms);
		}

		return services.BuildServiceProvider();
	}

	/// <summary>A registration with the experimental cipher added when asked for.</summary>
	public static ServiceProvider Create(bool optIn, bool profile = true) => Create(
		optIn ? static scope => scope.AddCipher(OWNER, SshAesGcmCipher.Aes256PrivateName) : null,
		profile);

	public static ISshRegistry Registry(ServiceProvider provider) => provider.GetRequiredService<ISshRegistry>();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public static SshEcdsaPrivateKey HostKey() => new(ECDsa.Create(ECCurve.NamedCurves.nistP384));

	/// <summary>Connects a transport of each registration to the other.</summary>
	public static async Task<(SshTransport Client, SshTransport Server)> ConnectAsync(
		ISshRegistry client,
		ISshRegistry server,
		ISshSigner hostKey,
		CancellationToken cancellationToken)
	{
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions accepting = new() { Registry = server, HostKeys = [hostKey] };
		Task<SshTransport> accepted = SshTransport.AcceptAsync(far, accepting, cancellationToken).AsTask();
		SshClientTransportOptions connecting = new() { Registry = client, HostName = "server.example.test", HostKeyVerifier = new TrustingVerifier() };
		SshTransport connected = await SshTransport.ConnectAsync(near, connecting, cancellationToken).ConfigureAwait(false);

		return (connected, await accepted.ConfigureAwait(false));
	}

	public static byte[] KexInit(string[] keyExchange, string[] ciphers, string[] macs) => new PeerDataWriter()
		.WriteByte(SshMessageNumbers.KEXINIT)
		.WriteRaw(new byte[16])
		.WriteNameList(keyExchange)
		.WriteNameList("ecdsa-sha2-nistp384")
		.WriteNameList(ciphers)
		.WriteNameList(ciphers)
		.WriteNameList(macs)
		.WriteNameList(macs)
		.WriteNameList("none")
		.WriteNameList("none")
		.WriteNameList()
		.WriteNameList()
		.WriteBoolean(false)
		.WriteUInt32(0)
		.ToArray();

	internal sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}

/// <summary>A server transport of a registration and a peer that has read its KEXINIT.</summary>
internal sealed class OfferPeer : IAsyncDisposable
{
	private readonly SshEcdsaPrivateKey _hostKey;

	private OfferPeer(SshEcdsaPrivateKey hostKey, ScriptedPeer peer, Task<SshTransport> server, SshKeyExchangeInit offer)
	{
		_hostKey = hostKey;
		Peer = peer;
		Server = server;
		Offer = offer;
	}

	public ScriptedPeer Peer { get; }

	public Task<SshTransport> Server { get; }

	/// <summary>Gets what the server offers.</summary>
	public SshKeyExchangeInit Offer { get; }

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned peer owns both.")]
	public static async Task<OfferPeer> StartAsync(ISshRegistry registry, CancellationToken cancellationToken)
	{
		SshEcdsaPrivateKey hostKey = CnsaHost.HostKey();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = registry, HostKeys = [hostKey] };
		Task<SshTransport> server = SshTransport.AcceptAsync(far, options, cancellationToken).AsTask();
		ScriptedPeer peer = new(near);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, cancellationToken).ConfigureAwait(false);
		await peer.ReadLineAsync(cancellationToken).ConfigureAwait(false);
		SshKeyExchangeInit offer = SshKeyExchangeInit.Parse(await peer.ReadPacketAsync(cancellationToken).ConfigureAwait(false));

		return new OfferPeer(hostKey, peer, server, offer);
	}

	public async ValueTask DisposeAsync()
	{
		await Peer.DisposeAsync().ConfigureAwait(false);
		await ((Task)Server).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_hostKey.Dispose();
	}
}

/// <summary>A consumer's own finite-field group, which only says that it was chosen.</summary>
internal sealed class PluggedGroup : ISshKeyExchangeAlgorithm
{
	private readonly TaskCompletionSource _chosen = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public Task Chosen => _chosen.Task;

	public string Name => "diffie-hellman-group16-sha512";

	// The registry orders the methods by the length of their hash.
	public ISshHash Hash => SshSha2Hash.Sha512;

	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

	public SshServerProof ServerProof => SshServerProof.HostSignature;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	public int SecurityStrength => 150;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("Only the server side is used.");

	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		_chosen.TrySetResult();

		throw new SshException("The test has seen what it needs.");
	}
}
