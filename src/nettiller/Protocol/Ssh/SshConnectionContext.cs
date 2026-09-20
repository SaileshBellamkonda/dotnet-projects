// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

using Renci.SshNet;
using Renci.SshNet.Common;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Owns the connection information and the authentication resources for one connection attempt (the device, or the jump host) and verifies the host key the server presents.
/// </summary>
/// <remarks>
/// <para>
/// Created by <see cref="SshConnectionContextFactory"/>. The connecting code must attach <see cref="OnHostKeyReceived"/> to the client's <c>HostKeyReceived</c> event before connecting, and must
/// dispose this instance once the connection is no longer needed, which releases every authentication method and private key loaded for it.
/// </para>
/// <para>
/// The SSH library reports a rejected host key to its caller only as a generic connection failure, so the real reason is kept in <see cref="HostKeyRejectionReason"/> for the failure mapper to
/// recover. The key is verified against the pin of the <i>logical</i> endpoint (<see cref="Host"/> and <see cref="Port"/>): the device behind a jump host is reached at a loopback address, but its
/// key is pinned by the name the caller gave it.
/// </para>
/// <para>
/// A pin may list several fingerprints (a rotation set); the presented key is trusted when it equals any of them.
/// </para>
/// </remarks>
internal sealed class SshConnectionContext : IDisposable
{
	private readonly SshHostKeyVerificationMode _verification;

	private readonly IReadOnlyDictionary<string, string> _fingerprints;

	private readonly ILogger _logger;

	private readonly IReadOnlyList<IDisposable> _disposables;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshConnectionContext"/> class.</summary>
	/// <param name="connectionInfo">The connection information to pass to a client.</param>
	/// <param name="host">The logical host whose fingerprint is looked up (not the local address of a forwarded port).</param>
	/// <param name="port">The logical port.</param>
	/// <param name="verification">How the host key is verified.</param>
	/// <param name="fingerprints">The trusted fingerprints keyed by <c>host:port</c>, <c>host@port</c> or host (see <see cref="HostKeyPins"/>).</param>
	/// <param name="disposables">The authentication resources released with this context.</param>
	/// <param name="logger">The logger for host-key warnings.</param>
	internal SshConnectionContext(
		ConnectionInfo connectionInfo,
		string host,
		int port,
		SshHostKeyVerificationMode verification,
		IReadOnlyDictionary<string, string> fingerprints,
		IReadOnlyList<IDisposable> disposables,
		ILogger logger)
	{
		ConnectionInfo = connectionInfo;
		Host = host;
		Port = port;
		_verification = verification;
		_fingerprints = fingerprints;
		_disposables = disposables;
		_logger = logger;
	}

	/// <summary>Gets the connection information.</summary>
	/// <value>The information to pass to a client constructor.</value>
	internal ConnectionInfo ConnectionInfo { get; }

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

	/// <summary>Verifies the host key presented by the server against the configured policy.</summary>
	/// <param name="sender">The event source; not used.</param>
	/// <param name="e">The event data; <see cref="HostKeyEventArgs.CanTrust"/> is set by this method.</param>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>Must be attached before connecting; attaching afterwards is a silent no-op and leaves the connection unverified. Runs on the connection's message-loop thread and never blocks.</remarks>
	internal void OnHostKeyReceived(object? sender, HostKeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		// The SSH library starts every presented key as trusted. Untrusted is the default here, so a path that ends in an exception before it decides can never leave the key trusted.
		e.CanTrust = false;

		HostKeyName = e.HostKeyName;
		HostKeyFingerprintSha256 = e.FingerPrintSHA256;

		if (_verification == SshHostKeyVerificationMode.AcceptAny)
		{
			e.CanTrust = true;
			SshLog.HostKeyNotVerified(_logger, Host, e.FingerPrintSHA256);
			return;
		}

		// The transport refuses a Strict connection without an entry for the endpoint before any socket is opened. The entry for host:port is looked up first and is authoritative; the
		// entry for the bare host pins every other port.
		string endpoint = HostKeyPins.EndpointKey(Host, Port);
		if (!HostKeyPins.TryGet(_fingerprints, Host, Port, out string? configured))
		{
			HostKeyRejectionReason = $"SSH host key verification failed for '{endpoint}': no trusted fingerprint is configured (the server presented SHA256:{e.FingerPrintSHA256}).";
			e.CanTrust = false;
			return;
		}

		string presented = HostKeyPins.NormalizeFingerprint(e.FingerPrintSHA256);
		string[] expected = [.. SshOptionsValidator.SplitFingerprints(configured).Select(HostKeyPins.NormalizeFingerprint)];
		if (expected.Contains(presented, StringComparer.Ordinal))
		{
			e.CanTrust = true;
			return;
		}

		string described = string.Join(", ", expected.Select(static fingerprint => $"SHA256:{fingerprint}"));
		HostKeyRejectionReason = expected.Length == 1
			? $"SSH host key verification failed for '{endpoint}': the server presented SHA256:{presented} but the configured fingerprint is {described}."
			: $"SSH host key verification failed for '{endpoint}': the server presented SHA256:{presented} but the configured fingerprints are {described}.";
		e.CanTrust = false;
		SshLog.HostKeyRejected(_logger, endpoint, presented);
	}

	/// <summary>Releases every authentication method and private key created for this connection attempt.</summary>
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
}
