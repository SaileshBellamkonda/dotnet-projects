// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Owns the SSH.NET <see cref="Renci.SshNet.ConnectionInfo"/> and authentication resources for a single connection
/// attempt, and verifies the host key presented by the server.
/// </summary>
/// <remarks>
/// <para>
/// Created by <see cref="SshConnectionFactory.Create"/>. Callers must attach <see cref="OnHostKeyReceived"/> to the
/// SSH.NET client's <c>HostKeyReceived</c> event before connecting, and must dispose this instance once the
/// connection is no longer needed, which releases every authentication method and private key loaded for it.
/// </para>
/// </remarks>
/// <seealso cref="SshConnectionFactory"/>
public sealed partial class SshConnectionContext : IDisposable
{
	private readonly SshOptions _options;
	private readonly ILogger? _logger;
	private readonly IReadOnlyList<IDisposable> _disposables;
	private bool _disposed;

	internal SshConnectionContext(
		ConnectionInfo connectionInfo,
		string host,
		int port,
		SshOptions options,
		IReadOnlyList<IDisposable> disposables,
		ILogger? logger)
	{
		ConnectionInfo = connectionInfo;
		Host = host;
		Port = port;
		_options = options;
		_disposables = disposables;
		_logger = logger;
	}

	/// <summary>
	/// Gets the SSH.NET connection information built from the merged configuration and request override.
	/// </summary>
	/// <value>A <see cref="Renci.SshNet.ConnectionInfo"/> instance, ready to pass to an SSH.NET client constructor.</value>
	public ConnectionInfo ConnectionInfo { get; }

	/// <summary>
	/// Gets the merged host that this connection targets.
	/// </summary>
	/// <value>A <see langword="string"/> containing a hostname or IP address.</value>
	public string Host { get; }

	/// <summary>
	/// Gets the merged port that this connection targets.
	/// </summary>
	/// <value>An <see langword="int"/> TCP port number.</value>
	public int Port { get; }

	/// <summary>
	/// Gets the name of the host key algorithm most recently presented by the server.
	/// </summary>
	/// <value>A <see langword="string"/>, or <see langword="null"/> if no host key has been received yet.</value>
	public string? HostKeyName { get; private set; }

	/// <summary>
	/// Gets the SHA-256 fingerprint of the host key most recently presented by the server.
	/// </summary>
	/// <value>A <see langword="string"/>, or <see langword="null"/> if no host key has been received yet.</value>
	public string? HostKeyFingerprintSha256 { get; private set; }

	/// <summary>
	/// Gets a human-readable reason the host key was rejected, if it was.
	/// </summary>
	/// <value>
	/// A <see langword="string"/> describing the mismatch, or <see langword="null"/> if the host key was accepted or
	/// has not yet been received.
	/// </value>
	/// <remarks>
	/// SSH.NET reports a rejected host key to the caller only as a generic connection failure. This property is how
	/// the real reason is recovered: the activity envelope inspects it from a catch block once the connection
	/// attempt has failed.
	/// </remarks>
	public string? HostKeyRejectionReason { get; private set; }

	/// <summary>
	/// Handles the SSH.NET client's host key event, verifying the presented key against configuration.
	/// </summary>
	/// <param name="sender">The event source. Not used.</param>
	/// <param name="e">The host key event data. <see cref="HostKeyEventArgs.CanTrust"/> is set based on <see cref="SshOptions.HostKeyVerification"/>.</param>
	/// <remarks>
	/// Must be attached to the client's <c>HostKeyReceived</c> event before connecting; attaching afterward is a
	/// silent no-op and leaves the connection unverified.
	/// </remarks>
	public void OnHostKeyReceived(object? sender, HostKeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		HostKeyName = e.HostKeyName;
		HostKeyFingerprintSha256 = e.FingerPrintSHA256;

		if (_options.HostKeyVerification == SshHostKeyVerificationMode.AcceptAny)
		{
			e.CanTrust = true;
			if (_logger is not null)
			{
				LogSshHostKeyNotVerified(_logger, Host, e.FingerPrintSHA256);
			}

			return;
		}

		// SshConnectionFactory.Create verified an entry exists for Host before this context was returned.
		string expected = _options.HostKeyFingerprints[Host];
		if (string.Equals(NormalizeFingerprint(expected), NormalizeFingerprint(e.FingerPrintSHA256), StringComparison.Ordinal))
		{
			e.CanTrust = true;
			return;
		}

		HostKeyRejectionReason =
			$"SSH host key verification failed for '{Host}': the server presented SHA256:{e.FingerPrintSHA256} " +
			$"but the configured fingerprint is SHA256:{expected}.";
		e.CanTrust = false;
		if (_logger is not null)
		{
			LogSshHostKeyMismatch(_logger, Host, e.FingerPrintSHA256, expected);
		}
	}

	/// <summary>
	/// Normalizes a SHA-256 host key fingerprint for comparison, tolerating the <c>SHA256:</c> prefix and base64 padding.
	/// </summary>
	/// <param name="fingerprint">The fingerprint to normalize.</param>
	/// <returns>The fingerprint with any leading <c>SHA256:</c> prefix and trailing base64 padding removed.</returns>
	/// <remarks>
	/// <see cref="HostKeyEventArgs.FingerPrintSHA256"/> returns unpadded base64, while fingerprints copied from
	/// <c>ssh-keygen -lf</c> carry a <c>SHA256:</c> prefix and full padding. Comparison beyond this normalization is
	/// ordinal and case-sensitive: base64 is case-significant, so the two fingerprints are never lowercased.
	/// </remarks>
	internal static string NormalizeFingerprint(string fingerprint)
	{
		ArgumentNullException.ThrowIfNull(fingerprint);

		ReadOnlySpan<char> span = fingerprint.AsSpan().Trim();
		if (span.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
		{
			span = span["SHA256:".Length..];
		}

		return span.TrimEnd('=').ToString();
	}

	/// <summary>
	/// Logs that an SSH host key was accepted without verification.
	/// </summary>
	/// <param name="logger">The <see cref="ILogger"/> instance.</param>
	/// <param name="host">The host whose key was accepted.</param>
	/// <param name="fingerprint">The SHA-256 fingerprint of the accepted host key.</param>
	/// <remarks>
	/// Emitted whenever host key verification is configured to accept any key, which disables protection against
	/// machine-in-the-middle attacks. Intended for bootstrap and development use only.
	/// </remarks>
	[LoggerMessage(LogLevel.Warning, "SSH host key for {host} was accepted without verification. Fingerprint: SHA256:{fingerprint}.")]
	private static partial void LogSshHostKeyNotVerified(ILogger logger, string host, string fingerprint);

	/// <summary>
	/// Logs an SSH host key verification failure.
	/// </summary>
	/// <param name="logger">The <see cref="ILogger"/> instance.</param>
	/// <param name="host">The host whose presented key did not match the configured fingerprint.</param>
	/// <param name="presented">The SHA-256 fingerprint presented by the server.</param>
	/// <param name="expected">The SHA-256 fingerprint configured as trusted for <paramref name="host"/>.</param>
	[LoggerMessage(LogLevel.Error, "SSH host key verification failed for {host}. Presented SHA256:{presented}, expected SHA256:{expected}.")]
	private static partial void LogSshHostKeyMismatch(ILogger logger, string host, string presented, string expected);

	/// <summary>
	/// Releases every authentication method and private key resource created for this connection attempt.
	/// </summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}
}
