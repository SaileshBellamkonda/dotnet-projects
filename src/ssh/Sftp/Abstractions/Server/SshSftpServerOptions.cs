// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The settings of file transfer on a server.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it, and a session copies it when it starts. A server does not start
/// with a limit that is zero or negative, or a version range it does not support. Bandwidth is measured with the
/// <see cref="TimeProvider"/> of the container.
/// </para>
/// <para>
/// The quotas are those of a user across all sessions. The quota ledger of the SFTP server counts what a user holds: the
/// bytes of each file name, and each file, link and folder as an entry. The built-in ledger first counts everything
/// below the home folder of the user's file system, so users who share a folder are each counted all of it; give each
/// their own for a quota of each. What cannot be listed or looked at below the home folder is not
/// counted; while the home folder itself cannot be listed, changes that need the count fail. After that first count,
/// what other users or programs change below the folder is not seen. A <c>copy-file</c> that would not fit is refused
/// before it writes; one that fails on the way, as on a full disk, leaves its target partly written.
/// </para>
/// <para>
/// A bandwidth limit holds back the data of reads, writes and added extensions. What is read and written within the
/// server, by <c>copy-file</c>, <c>copy-data</c> and <c>check-file</c>, is not held back and not charged to it.
/// </para>
/// <para>
/// A request on a handle is put to the path policies with the path the handle was opened with, and reading and writing
/// with the access it was opened for. Renaming a file or folder while it is open does not change which rules its handle
/// is under.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSftpServerOptions
{
	/// <summary>Gets or sets a value that indicates whether the server offers file transfer.</summary>
	/// <value>
	/// <see langword="false"/> by default. It also takes an <c>ISshSftpFileSystemProvider</c>; without both, a request
	/// for the subsystem is refused.
	/// </value>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets the oldest protocol version that is served.</summary>
	/// <value>3 by default.</value>
	public int MinimumVersion { get; set; } = 3;

	/// <summary>Gets or sets the newest protocol version that is served.</summary>
	/// <value>6 by default.</value>
	public int MaximumVersion { get; set; } = 6;

	/// <summary>Gets or sets the most handles one session has open.</summary>
	/// <value>128 by default. An open beyond it answers with a failure.</value>
	public int MaximumOpenHandles { get; set; } = 128;

	/// <summary>Gets or sets the most requests of one session that are read and not yet answered.</summary>
	/// <value>64 by default. Further requests wait in the channel.</value>
	public int MaximumOutstandingRequests { get; set; } = 64;

	/// <summary>Gets or sets the most bytes of one session in one second.</summary>
	/// <value><see langword="null"/>, the default, for no limit. A limit delays requests and never fails them.</value>
	public long? MaximumBytesPerSecondPerSession { get; set; }

	/// <summary>Gets or sets the most bytes of all sessions of one user in one second.</summary>
	/// <value><see langword="null"/>, the default, for no limit. A limit delays requests and never fails them.</value>
	public long? MaximumBytesPerSecondPerUser { get; set; }

	/// <summary>Gets or sets how many bytes can pass at once before a bandwidth limit delays.</summary>
	/// <value>0, the default, for no allowance.</value>
	public long BandwidthBurstBytes { get; set; }

	/// <summary>Gets or sets the most bytes the files of one user hold.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for no quota. A write that would pass it writes nothing. What counts is all
	/// that the folder served to the user holds, so users who share a folder each have everything in it counted against
	/// them; give each user a folder of their own for a quota of their own.
	/// </value>
	public long? MaximumBytesPerUser { get; set; }

	/// <summary>Gets or sets the most entries of one user: files, links and folders.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for no quota. It counts as <see cref="MaximumBytesPerUser"/> does: everything
	/// in the folder served to the user, whoever made it.
	/// </value>
	public long? MaximumFilesPerUser { get; set; }

	/// <summary>Gets or sets a value that indicates whether temporary folders are removed when the connection closes.</summary>
	/// <value>
	/// <see langword="false"/> by default: the client removes them. When set, a folder made by <c>make-temp-folder</c>
	/// and its contents are removed, as far as the path policies let the user remove them. Either way, one session can have
	/// 128 such folders at once.
	/// </value>
	public bool RemoveTemporaryDirectoriesOnClose { get; set; }

	/// <summary>Gets or sets a value that indicates whether the two paths of a symbolic link are read the other way round.</summary>
	/// <value>
	/// <see langword="false"/> by default: the link and then its target, as draft-ietf-secsh-filexfer-02 section 6.10
	/// prints them. Set it for clients that send the target first; it then holds for every client of this server. It
	/// changes <c>SSH_FXP_SYMLINK</c> only, so nothing with version 6.
	/// </value>
	public bool SwapSymbolicLinkPaths { get; set; }

	/// <summary>Gets or sets what the server says it is, with the <c>vendor-id</c> extension.</summary>
	/// <value><see langword="null"/>, the default, to say nothing.</value>
	public SshSftpVendorId? VendorId { get; set; }

	/// <summary>Gets the built-in extensions that are switched off.</summary>
	/// <value>
	/// Extension names, such as <c>home-directory</c>; empty by default. A named one is neither announced nor answered:
	/// its requests get the status for an unsupported operation.
	/// </value>
	public IList<string> DisabledExtensions { get; } = [];

	/// <summary>Gets or sets the privileged open options that reach the file system.</summary>
	/// <value>
	/// Of <see cref="SshSftpOpenOptions.Backup"/>, <see cref="SshSftpOpenOptions.BackupStream"/>,
	/// <see cref="SshSftpOpenOptions.OverrideOwner"/> and <see cref="SshSftpOpenOptions.AccessAuditAlarmInfo"/>, those
	/// that are passed on. None by default: an open that asks for one is refused as permission denied, because a file
	/// system that honours it goes around its access control lists.
	/// </value>
	public SshSftpOpenOptions AllowedPrivilegedOpenOptions { get; set; }
}
