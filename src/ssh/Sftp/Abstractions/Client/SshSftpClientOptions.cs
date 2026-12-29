// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// The settings of file transfer on a client.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it, and a client copies it when it is opened.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSftpClientOptions
{
	/// <summary>Gets or sets a value that indicates whether file transfer can be opened.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets the oldest protocol version that is accepted.</summary>
	/// <value>3 by default. A server that answers with an older one is refused.</value>
	public int MinimumVersion { get; set; } = 3;

	/// <summary>Gets or sets the newest protocol version that is asked for.</summary>
	/// <value>6 by default.</value>
	public int MaximumVersion { get; set; } = 6;

	/// <summary>Gets or sets the most requests a client has outstanding, all its calls and transfers together.</summary>
	/// <value>
	/// 64 by default. A request whose caller stopped waiting frees its place; when more than four times as many of them
	/// are without a reply, the client gives the session up.
	/// </value>
	public int MaximumOutstandingRequests { get; set; } = 64;

	/// <summary>Gets or sets the data bytes one request of a transfer reads or writes.</summary>
	/// <value>32768 by default.</value>
	public int RequestLength { get; set; } = 32768;

	/// <summary>Gets or sets how many replies in a row without content and without an end fail a read, a listing or a transfer.</summary>
	/// <value>3 by default; at least 1.</value>
	public int EmptyReplyLimit { get; set; } = 3;

	/// <summary>Gets or sets a value that indicates whether the two paths of a symbolic link are sent the other way round.</summary>
	/// <value>
	/// <see langword="false"/> by default: the link and then its target, as draft-ietf-secsh-filexfer-02 section 6.10
	/// prints them. Set it for a server that expects the target first. It changes <c>SSH_FXP_SYMLINK</c> only, so nothing
	/// with version 6.
	/// </value>
	public bool SwapSymbolicLinkPaths { get; set; }
}
