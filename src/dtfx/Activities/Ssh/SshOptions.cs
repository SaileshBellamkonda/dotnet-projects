// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents configuration settings for SSH and SFTP connections, including credentials, timeouts, and host key
/// verification.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Host"/> and <see cref="Port"/> may be overridden per activity request via
/// <see cref="SshConnectionOverrideV1"/>. Every other member of this class — including
/// <see cref="Username"/> and every credential — is a worker-side configuration concern and is never accepted from
/// an activity request, so it can never be written into the DTFx orchestration history.
/// </para>
/// <para>
/// Store <see cref="Password"/>, <see cref="PrivateKey"/>, and <see cref="PrivateKeyPassphrase"/> using application
/// secrets, environment variables, or a secure configuration provider. Never commit credentials to source control.
/// </para>
/// <para>
/// This class carries no <see cref="RequiredAttribute"/> annotations: nothing in this solution calls
/// <c>ValidateDataAnnotations()</c> or <c>AddOptionsWithValidateOnStart()</c>, so such attributes would be
/// decorative. A composition root that wants startup validation should implement
/// <c>IValidateOptions&lt;SshOptions&gt;</c> and validate <see cref="Username"/> together with the credential
/// options; <see cref="Host"/> is deliberately not validated at startup because it may be legitimately left unset
/// when every caller supplies it per request.
/// </para>
/// </remarks>
/// <seealso cref="SshHostKeyVerificationMode"/>
public sealed class SshOptions
{
	/// <summary>
	/// Gets or sets the hostname or IP address of the SSH server.
	/// </summary>
	/// <value>A <see langword="string"/> containing the SSH server hostname or IP address, or <see langword="null"/> if every caller supplies it per request.</value>
	public string? Host { get; set; }

	/// <summary>
	/// Gets or sets the TCP port of the SSH server.
	/// </summary>
	/// <value>An <see langword="int"/> representing the TCP port number. Default is <c>22</c>.</value>
	public int Port { get; set; } = 22;

	/// <summary>
	/// Gets or sets the username to authenticate as.
	/// </summary>
	/// <value>A <see langword="string"/> containing the SSH username, or <see langword="null"/> if not yet configured.</value>
	/// <remarks>
	/// Unlike <see cref="Host"/> and <see cref="Port"/>, this property can never be overridden by an activity
	/// request: the account an SSH session authenticates as is exclusively a configuration concern.
	/// </remarks>
	public string? Username { get; set; }

	/// <summary>
	/// Gets or sets the password used for password and keyboard-interactive authentication.
	/// </summary>
	/// <value>A <see langword="string"/> containing the password, or <see langword="null"/> if password authentication is not configured.</value>
	public string? Password { get; set; }

	/// <summary>
	/// Gets or sets the PEM-encoded private key content used for public key authentication.
	/// </summary>
	/// <value>A <see langword="string"/> containing PEM key text, or <see langword="null"/> if not configured.</value>
	/// <remarks>Takes precedence over <see cref="PrivateKeyPath"/> when both are configured; SSH.NET attempts both if present.</remarks>
	public string? PrivateKey { get; set; }

	/// <summary>
	/// Gets or sets the path to a private key file on the worker's filesystem, used for public key authentication.
	/// </summary>
	/// <value>A <see langword="string"/> containing a filesystem path, or <see langword="null"/> if not configured.</value>
	public string? PrivateKeyPath { get; set; }

	/// <summary>
	/// Gets or sets the passphrase protecting <see cref="PrivateKey"/> or <see cref="PrivateKeyPath"/>.
	/// </summary>
	/// <value>A <see langword="string"/> containing the passphrase, or <see langword="null"/> if the key is not encrypted.</value>
	public string? PrivateKeyPassphrase { get; set; }

	/// <summary>
	/// Gets or sets whether keyboard-interactive authentication is attempted using <see cref="Password"/> when the server requests it.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to answer keyboard-interactive password prompts with <see cref="Password"/>; otherwise, <see langword="false"/>.
	/// Defaults to <see langword="true"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// Many <c>sshd</c> configurations disable password authentication and offer only keyboard-interactive; without
	/// this, password authentication can fail even though a password is configured correctly.
	/// </para>
	/// <para>
	/// Only a prompt whose text contains "password" or "passcode", in any case, is answered with <see cref="Password"/>.
	/// Every other prompt, such as one for a one-time code or a user name, gets an empty answer.
	/// </para>
	/// </remarks>
	public bool AllowKeyboardInteractive { get; set; } = true;

	/// <summary>
	/// Gets or sets the maximum time to wait for the SSH connection to be established.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 30 seconds.</value>
	public TimeSpan ConnectionTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets or sets the default maximum time to wait for a command to complete.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 5 minutes. May be overridden per request.</value>
	/// <remarks>
	/// Every DTFx activity method runs with cancellation effectively disabled (see the DTFx worker's activity
	/// dispatch internals), so this timeout, together with <see cref="ConnectionTimeout"/>, is the only protection
	/// against a hung remote command pinning a worker thread indefinitely. SSH.NET's own default is infinite; do not
	/// leave this unset.
	/// </remarks>
	public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>
	/// Gets or sets the interval at which a keepalive message is sent to the server.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 30 seconds.</value>
	/// <remarks>
	/// This is a deliberate departure from SSH.NET's own default of an infinite interval (no keepalive). Sending a
	/// periodic keepalive prevents a long-running command's session from being silently dropped by an idle-timeout
	/// on an intermediate firewall or the server itself.
	/// </remarks>
	public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets or sets the maximum time to wait for an individual SFTP operation to complete.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 10 minutes.</value>
	public TimeSpan SftpOperationTimeout { get; set; } = TimeSpan.FromMinutes(10);

	/// <summary>
	/// Gets or sets the maximum number of characters of standard output or standard error captured per command.
	/// </summary>
	/// <value>An <see langword="int"/> counting characters, not bytes. Defaults to 65,536.</value>
	/// <remarks>
	/// <para>
	/// Bounds how much a single command can add to the DTFx orchestration history, and how much of its output the worker keeps. Each
	/// stream is read while the command runs: output beyond this length is dropped as it arrives and the corresponding truncation flag on
	/// the result is set. Beyond the kept text, memory holds only what SSH.NET has received and the activity has not yet read.
	/// </para>
	/// <para>
	/// Zero or a negative value removes the limit.
	/// </para>
	/// </remarks>
	public int MaxOutputLength { get; set; } = 65_536;

	/// <summary>
	/// Gets or sets the maximum number of decoded bytes permitted for an inline SFTP transfer.
	/// </summary>
	/// <value>A <see langword="long"/> counting bytes. Defaults to 65,536.</value>
	/// <remarks>
	/// Applies to both <see cref="SftpUploadRequestV1.InlineContentBase64"/> and
	/// <see cref="SftpDownloadRequestV1.ReturnInlineContent"/>. Checked before any bytes are decoded or buffered, so
	/// an oversized request fails cheaply.
	/// </remarks>
	public long MaxInlineTransferBytes { get; set; } = 65_536;

	/// <summary>
	/// Gets the filesystem directories an SFTP transfer's <c>LocalPath</c> is confined to.
	/// </summary>
	/// <value>
	/// A list of absolute directory paths. Always initialized to an empty list, never <see langword="null"/>.
	/// Empty by default, which rejects <em>every</em> <c>LocalPath</c> — see the remarks.
	/// </value>
	/// <remarks>
	/// <para>
	/// <strong>Secure by default.</strong> <c>SftpUploadRequestV1.LocalPath</c>/<c>SftpDownloadRequestV1.LocalPath</c>
	/// are activity input, which can originate from an orchestration start payload — unrestricted, they let a caller
	/// read or write any file the worker process can reach. Populate this with every directory a transfer is
	/// legitimately allowed to touch; a <c>LocalPath</c> that does not resolve inside one of them fails with a
	/// <see cref="DurableTaskFailureException"/> before any connection is opened, including a relative path, a
	/// <c>..</c> escape, or a symlink whose target resolves outside every configured root.
	/// </para>
	/// <para>
	/// Not a defense against every attacker with filesystem access: a symlink created after the check but before
	/// the transfer opens the file (a check-then-open race), or a hard link already present inside an allowed
	/// root, are both outside what a path check alone can close. Both require write access to a directory this
	/// worker already trusts.
	/// </para>
	/// </remarks>
	public IList<string> AllowedLocalRoots { get; } = [];

	/// <summary>
	/// Gets or sets how the host key presented by the server is verified.
	/// </summary>
	/// <value>An <see cref="SshHostKeyVerificationMode"/> value. Defaults to <see cref="SshHostKeyVerificationMode.Strict"/>.</value>
	public SshHostKeyVerificationMode HostKeyVerification { get; set; } = SshHostKeyVerificationMode.Strict;

	/// <summary>
	/// Gets the trusted SHA-256 host key fingerprints, keyed by host name.
	/// </summary>
	/// <value>
	/// A <see cref="Dictionary{TKey, TValue}"/> mapping host name to a fingerprint in <c>SHA256:&lt;base64&gt;</c>
	/// or bare base64 form. Always initialized to an empty dictionary, never <see langword="null"/>.
	/// </value>
	/// <remarks>
	/// Keyed by host, not a flat list: because <see cref="SshConnectionOverrideV1.Host"/> can
	/// redirect a request to any host, a flat list of trusted fingerprints would let a fingerprint trusted for one
	/// host silently authorize a connection to a different one. Under
	/// <see cref="SshHostKeyVerificationMode.Strict"/>, a host with no entry here is refused before a socket is
	/// opened. Populate this by running the connectivity probe activity against a host once with
	/// <see cref="SshHostKeyVerificationMode.AcceptAny"/> in a non-production configuration, then switch back to
	/// <see cref="SshHostKeyVerificationMode.Strict"/>.
	/// </remarks>
	public Dictionary<string, string> HostKeyFingerprints { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Gets or sets whether an activity request may override <see cref="Host"/> and <see cref="Port"/>.
	/// </summary>
	/// <value><see langword="true"/> to allow per-request overrides; otherwise, <see langword="false"/>. Defaults to <see langword="false"/>.</value>
	/// <remarks>
	/// When <see langword="false"/> (the default), a request can reach only the configured <see cref="Host"/> and <see cref="Port"/>:
	/// an activity request that supplies a connection override fails with a <see cref="DurableTaskFailureException"/> rather than
	/// silently ignoring it. Setting it to <see langword="true"/> lets a request redirect the configured credentials to any host and port.
	/// </remarks>
	public bool AllowRequestConnectionOverride { get; set; }

	/// <summary>
	/// Gets or sets an optional delegate to further configure the SSH.NET <see cref="ConnectionInfo"/> before connecting.
	/// </summary>
	/// <value>An <see cref="Action{ConnectionInfo}"/> delegate, or <see langword="null"/>.</value>
	/// <remarks>
	/// Invoked last, after every other setting on this class has been applied, so it can override anything —
	/// for example, a proxy, preferred key exchange algorithms, or <c>MaxSessions</c>.
	/// </remarks>
	public Action<ConnectionInfo>? ConfigureConnectionInfo { get; set; }
}
