// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Represents configuration settings for SSH and SFTP connections, including credentials, timeouts, and host key
/// verification.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Host"/> and <see cref="Port"/> may be overridden per step request via <see cref="SshConnectionOverrideV1"/>.
/// Every other member of this class — including <see cref="Username"/> and every credential — is a worker-side
/// configuration concern and is never accepted from a workflow request, so it can never be written into the
/// workflow history.
/// </para>
/// <para>
/// Store <see cref="Password"/>, <see cref="PrivateKey"/>, and <see cref="PrivateKeyPassphrase"/> using application
/// secrets, environment variables, or a secure configuration provider. Never commit credentials to source control.
/// </para>
/// </remarks>
/// <seealso cref="SshHostKeyVerificationMode"/>
public sealed class SshOptions
{
	/// <summary>Gets or sets the hostname or IP address of the SSH server.</summary>
	/// <value>A <see langword="string"/>, or <see langword="null"/> if every caller supplies it per request.</value>
	public string? Host { get; set; }

	/// <summary>Gets or sets the TCP port of the SSH server.</summary>
	/// <value>An <see langword="int"/>. Default is <c>22</c>.</value>
	public int Port { get; set; } = 22;

	/// <summary>Gets or sets the username to authenticate as.</summary>
	/// <value>A <see langword="string"/>, or <see langword="null"/> if not yet configured.</value>
	/// <remarks>
	/// Unlike <see cref="Host"/> and <see cref="Port"/>, this property can never be overridden by a workflow
	/// request: the account an SSH session authenticates as is exclusively a configuration concern.
	/// </remarks>
	[Required]
	public string? Username { get; set; }

	/// <summary>Gets or sets the password used for password and keyboard-interactive authentication.</summary>
	/// <value>A <see langword="string"/>, or <see langword="null"/> if password authentication is not configured.</value>
	public string? Password { get; set; }

	/// <summary>Gets or sets the PEM-encoded private key content used for public key authentication.</summary>
	/// <value>A <see langword="string"/> containing PEM key text, or <see langword="null"/> if not configured.</value>
	/// <remarks>Takes precedence over <see cref="PrivateKeyPath"/> when both are configured; SSH.NET attempts both if present.</remarks>
	public string? PrivateKey { get; set; }

	/// <summary>Gets or sets the path to a private key file on the worker's filesystem, used for public key authentication.</summary>
	/// <value>A <see langword="string"/> containing a filesystem path, or <see langword="null"/> if not configured.</value>
	public string? PrivateKeyPath { get; set; }

	/// <summary>Gets or sets the passphrase protecting <see cref="PrivateKey"/> or <see cref="PrivateKeyPath"/>.</summary>
	/// <value>A <see langword="string"/>, or <see langword="null"/> if the key is not encrypted.</value>
	public string? PrivateKeyPassphrase { get; set; }

	/// <summary>Gets or sets whether keyboard-interactive authentication is attempted using <see cref="Password"/> when the server requests it.</summary>
	/// <value><see langword="true"/> to answer keyboard-interactive prompts with <see cref="Password"/>; otherwise, <see langword="false"/>. Defaults to <see langword="true"/>.</value>
	/// <remarks>
	/// Many <c>sshd</c> configurations disable password authentication and offer only keyboard-interactive; without
	/// this, password authentication can fail even though a password is configured correctly.
	/// </remarks>
	public bool AllowKeyboardInteractive { get; set; } = true;

	/// <summary>Gets or sets the maximum time to wait for the SSH connection to be established.</summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 30 seconds.</value>
	public TimeSpan ConnectionTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the default maximum time to wait for a command to complete.</summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 5 minutes. May be overridden per request.</value>
	/// <remarks>
	/// The step methods observe the cancellation token of the run, so a worker abort, a lost lease or an attempt timeout ends
	/// the wait for a command. This timeout, together with <see cref="ConnectionTimeout"/>, still bounds a hung remote command
	/// in addition to that token: a step without an attempt timeout has no other bound while its worker keeps its lease.
	/// SSH.NET's own default is infinite; do not leave this unset.
	/// </remarks>
	public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the interval at which a keepalive message is sent to the server.</summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 30 seconds.</value>
	/// <remarks>
	/// This is a deliberate departure from SSH.NET's own default of an infinite interval (no keepalive). Sending a
	/// periodic keepalive prevents a long-running command's session from being silently dropped by an idle-timeout
	/// on an intermediate firewall or the server itself.
	/// </remarks>
	public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the maximum time to wait for an individual SFTP operation to complete.</summary>
	/// <value>A <see cref="TimeSpan"/>. Defaults to 10 minutes.</value>
	public TimeSpan SftpOperationTimeout { get; set; } = TimeSpan.FromMinutes(10);

	/// <summary>Gets or sets the maximum number of characters of standard output or standard error captured per command.</summary>
	/// <value>An <see langword="int"/> counting characters, not bytes. Defaults to 65,536.</value>
	/// <remarks>
	/// Bounds how much a single command can add to the workflow history. Output beyond this length is discarded and
	/// the corresponding truncation flag on the result is set.
	/// </remarks>
	public int MaxOutputLength { get; set; } = 65_536;

	/// <summary>Gets or sets the maximum number of decoded bytes permitted for an inline SFTP transfer.</summary>
	/// <value>A <see langword="long"/> counting bytes. Defaults to 65,536.</value>
	/// <remarks>
	/// Applies to both <see cref="SftpUploadRequestV1.InlineContentBase64"/> and
	/// <see cref="SftpDownloadRequestV1.ReturnInlineContent"/>. Checked before any bytes are decoded or buffered, so
	/// an oversized request fails cheaply, and enforced again while a download is read, so a remote file that grows after
	/// its size was read cannot pass the limit.
	/// </remarks>
	public long MaxInlineTransferBytes { get; set; } = 65_536;

	/// <summary>Gets or sets the most entries <c>Sftp/List</c> returns.</summary>
	/// <value>An <see langword="int"/> greater than zero. Defaults to 1,000.</value>
	public int MaxListEntries { get; set; } = 1_000;

	/// <summary>Gets or sets the most entries an SFTP step reads from the server to list a folder or to find a name in one.</summary>
	/// <value>An <see langword="int"/> greater than zero. Defaults to 100,000.</value>
	/// <remarks>
	/// The <c>.</c> and <c>..</c> entries that a server sends for each folder count too. <c>Sftp/Move</c>, <c>Sftp/Delete</c> and
	/// <c>Sftp/CreateDirectory</c> read a folder to find a name in it, so a name beyond this many entries is not found and the step fails.
	/// The limit acts on entries as they arrive: SSH.NET takes one reply of the server whole, whatever size it states, as it does for a
	/// download.
	/// </remarks>
	public int MaxListVisitedEntries { get; set; } = 100_000;

	/// <summary>Gets or sets the most entries below a folder that a recursive <c>Sftp/Delete</c> removes.</summary>
	/// <value>An <see langword="int"/> greater than zero. Defaults to 10,000.</value>
	/// <remarks>Files, links and folders all count. They are counted before anything is deleted.</remarks>
	public int MaxDeleteEntries { get; set; } = 10_000;

	/// <summary>Gets the filesystem directories an SFTP transfer's <c>LocalPath</c> is confined to.</summary>
	/// <value>
	/// A list of absolute directory paths. Always initialized to an empty list, never <see langword="null"/>.
	/// Empty by default, which rejects <em>every</em> <c>LocalPath</c> — see the remarks.
	/// </value>
	/// <remarks>
	/// <para>
	/// <strong>Secure by default.</strong> <c>SftpUploadRequestV1.LocalPath</c>/<c>SftpDownloadRequestV1.LocalPath</c>
	/// are step input, which can originate from a workflow start payload — unrestricted, they let a caller read or
	/// write any file the worker process can reach. Populate this with every directory a transfer is legitimately
	/// allowed to touch; a <c>LocalPath</c> that does not resolve inside one of them fails with a
	/// <see cref="StepFailureException"/> before any connection is opened, including a relative path, a <c>..</c>
	/// escape, or a symlink whose target resolves outside every configured root.
	/// </para>
	/// <para>
	/// Not a defense against every attacker with filesystem access: a symlink created after the check but before
	/// the transfer opens the file (a check-then-open race), or a hard link already present inside an allowed
	/// root, are both outside what a path check alone can close. Both require write access to a directory this
	/// worker already trusts.
	/// </para>
	/// </remarks>
	public IList<string> AllowedLocalRoots { get; } = [];

	/// <summary>Gets or sets how the host key presented by the server is verified.</summary>
	/// <value>An <see cref="SshHostKeyVerificationMode"/> value. Defaults to <see cref="SshHostKeyVerificationMode.Strict"/>.</value>
	public SshHostKeyVerificationMode HostKeyVerification { get; set; } = SshHostKeyVerificationMode.Strict;

	/// <summary>Gets the trusted SHA-256 host key fingerprints, keyed by host name.</summary>
	/// <value>
	/// A <see cref="Dictionary{TKey, TValue}"/> mapping host name to a fingerprint in <c>SHA256:&lt;base64&gt;</c>
	/// or bare base64 form. Always initialized to an empty dictionary, never <see langword="null"/>.
	/// </value>
	/// <remarks>
	/// Keyed by host, not a flat list: because <see cref="SshConnectionOverrideV1.Host"/> can redirect a request to
	/// any host, a flat list of trusted fingerprints would let a fingerprint trusted for one host silently authorize
	/// a connection to a different one. Under <see cref="SshHostKeyVerificationMode.Strict"/>, a host with no entry
	/// here is refused before a socket is opened. Populate this by running the connectivity probe step against a
	/// host once with <see cref="SshHostKeyVerificationMode.AcceptAny"/> in a non-production configuration, then
	/// switch back to <see cref="SshHostKeyVerificationMode.Strict"/>.
	/// </remarks>
	public Dictionary<string, string> HostKeyFingerprints { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets whether a step request may override <see cref="Host"/> and <see cref="Port"/>.</summary>
	/// <value><see langword="true"/> to allow per-request overrides; otherwise, <see langword="false"/>. Defaults to <see langword="false"/>.</value>
	/// <remarks>
	/// When <see langword="false"/> (the default), a request can reach only the configured <see cref="Host"/> and <see cref="Port"/>:
	/// a step request that supplies a connection override fails with a <see cref="StepFailureException"/> rather than silently
	/// ignoring it. Setting it to <see langword="true"/> lets a request redirect the configured credentials to any host and port.
	/// </remarks>
	public bool AllowRequestConnectionOverride { get; set; }

	/// <summary>Gets or sets an optional delegate to further configure the SSH.NET <see cref="ConnectionInfo"/> before connecting.</summary>
	/// <value>An <see cref="Action{ConnectionInfo}"/> delegate, or <see langword="null"/>.</value>
	/// <remarks>
	/// Invoked last, after every other setting on this class has been applied, so it can override anything —
	/// for example, a proxy, preferred key exchange algorithms, or <c>MaxSessions</c>.
	/// </remarks>
	public Action<ConnectionInfo>? ConfigureConnectionInfo { get; set; }
}
