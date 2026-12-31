// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// One connection attempt to one endpoint (the device, or the jump host): the identity the client connects with, the authentication resources, and the check of the host key the server presents.
/// </summary>
/// <remarks>
/// <para>
/// Created by <see cref="SshConnectionContextFactory"/>. The instance is the host key verifier of its identity, so a pin decides before any credential is sent. It must be disposed once the
/// connection is made or has failed, which releases every private key loaded for it.
/// </para>
/// <para>
/// A rejected host key reaches the caller of the client as an exception of the library; the reason with both fingerprints is kept in <see cref="HostKeyRejectionReason"/> for the failure mapper to
/// report. The key is verified against the pin of the <i>logical</i> endpoint (<see cref="Host"/> and <see cref="Port"/>): a device behind a jump host is reached through that host, but its
/// key is pinned by the name the caller gave it.
/// </para>
/// <para>
/// A pin may list several fingerprints (a rotation set); the presented key is trusted when it equals any of them.
/// </para>
/// </remarks>
internal sealed class SshConnectionContext : ISshHostKeyVerifier, IDisposable
{
	private readonly SshHostKeyVerificationMode _verification;

	private readonly IReadOnlyDictionary<string, string> _fingerprints;

	private readonly ILogger _logger;

	private readonly IReadOnlyList<IDisposable> _disposables;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshConnectionContext"/> class.</summary>
	/// <param name="host">The logical host whose fingerprint is looked up.</param>
	/// <param name="port">The logical port.</param>
	/// <param name="username">The user to authenticate as.</param>
	/// <param name="methods">The authentication methods, in the order they are tried.</param>
	/// <param name="settings">The settings of the connection.</param>
	/// <param name="disposables">The authentication resources released with this context.</param>
	/// <remarks>
	/// The hook of <see cref="SshConnectionSettings.ConfigureIdentity"/> runs here, before anything is opened. The host trust it may have changed is put back: the pins decide.
	/// </remarks>
	/// <exception cref="InvalidOperationException">The identity hook of <see cref="SshConnectionSettings.ConfigureIdentity"/> returned no identity.</exception>
	internal SshConnectionContext(
		string host,
		int port,
		string username,
		IReadOnlyList<ISshClientAuthenticationMethod> methods,
		SshConnectionSettings settings,
		IReadOnlyList<IDisposable> disposables)
	{
		Host = host;
		Port = port;
		_verification = settings.Verification;
		_fingerprints = settings.Fingerprints;
		_logger = settings.Logger;
		_disposables = disposables;

		SshHostTrust trust = new() { Verifier = this };
		SshConnectionIdentity identity = new()
		{
			HostName = host,
			Port = port,
			UserName = username,
			Credentials = new SshCredentialSet { Methods = methods },
			HostTrust = trust,
		};
		if (settings.ConfigureIdentity is { } configure)
		{
			identity = configure(identity) ?? throw new InvalidOperationException("The connection identity hook returned no identity.");
			identity = identity with { HostTrust = trust };
		}

		Identity = identity;
	}

	/// <summary>Gets what the client connects with.</summary>
	/// <value>The identity of the endpoint.</value>
	internal SshConnectionIdentity Identity { get; }

	/// <summary>Gets the logical host this context verifies the host key for.</summary>
	/// <value>A host name or IP address.</value>
	internal string Host { get; }

	/// <summary>Gets the logical port.</summary>
	/// <value>A TCP port.</value>
	internal int Port { get; }

	/// <summary>Gets the algorithm name of the host key most recently presented by the server.</summary>
	/// <value>An algorithm name, or <see langword="null"/> before a host key was received.</value>
	internal string? HostKeyName { get; private set; }

	/// <summary>Gets the SHA-256 fingerprint of the host key most recently presented by the server.</summary>
	/// <value>An unpadded base64 fingerprint, or <see langword="null"/> before a host key was received.</value>
	internal string? HostKeyFingerprintSha256 { get; private set; }

	/// <summary>Gets the reason the host key was rejected, when it was.</summary>
	/// <value>A message naming the endpoint and both fingerprints, or <see langword="null"/> when the key was accepted or not yet received.</value>
	internal string? HostKeyRejectionReason { get; private set; }

	/// <inheritdoc/>
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		string presented = HostKeyPins.NormalizeFingerprint(SshFingerprint.Sha256(context.HostKey.Blob.Span));
		HostKeyName = context.Algorithm;
		HostKeyFingerprintSha256 = presented;

		return ValueTask.FromResult(new SshHostKeyVerification { Decision = Decide(presented) });
	}

	/// <summary>Releases every private key created for this connection attempt.</summary>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private SshHostKeyDecision Decide(string presented)
	{
		if (_verification == SshHostKeyVerificationMode.AcceptAny)
		{
			SshLog.HostKeyNotVerified(_logger, Host, presented);
			return SshHostKeyDecision.Trusted;
		}

		// The transport refuses a Strict connection without an entry for the endpoint before any socket is opened. The entry for host:port is looked up first and is authoritative; the
		// entry for the bare host pins every other port.
		string endpoint = HostKeyPins.EndpointKey(Host, Port);
		if (!HostKeyPins.TryGet(_fingerprints, Host, Port, out string? configured))
		{
			HostKeyRejectionReason = $"SSH host key verification failed for '{endpoint}': no trusted fingerprint is configured (the server presented SHA256:{presented}).";
			return SshHostKeyDecision.Rejected;
		}

		string[] expected = [.. SshOptionsValidator.SplitFingerprints(configured).Select(HostKeyPins.NormalizeFingerprint)];
		if (expected.Contains(presented, StringComparer.Ordinal))
		{
			return SshHostKeyDecision.Trusted;
		}

		string described = string.Join(", ", expected.Select(static fingerprint => $"SHA256:{fingerprint}"));
		HostKeyRejectionReason = expected.Length == 1
			? $"SSH host key verification failed for '{endpoint}': the server presented SHA256:{presented} but the configured fingerprint is {described}."
			: $"SSH host key verification failed for '{endpoint}': the server presented SHA256:{presented} but the configured fingerprints are {described}.";
		SshLog.HostKeyRejected(_logger, endpoint, presented);
		return SshHostKeyDecision.Rejected;
	}
}
