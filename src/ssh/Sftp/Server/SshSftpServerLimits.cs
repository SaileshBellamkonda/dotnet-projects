// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>The settings one session holds, as they were when it started.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed record SshSftpServerLimits(
	int MinimumVersion,
	int MaximumVersion,
	int MaximumOpenHandles,
	int MaximumOutstandingRequests,
	SshSftpOpenOptions AllowedPrivilegedOpenOptions,
	FrozenSet<string> DisabledExtensions,
	SshSftpVendorId? VendorId,
	bool RemoveTemporaryDirectoriesOnClose,
	bool SwapSymbolicLinkPaths)
{
	public static SshSftpServerLimits From(SshSftpServerOptions options) => new(
		options.MinimumVersion,
		options.MaximumVersion,
		options.MaximumOpenHandles,
		options.MaximumOutstandingRequests,
		options.AllowedPrivilegedOpenOptions,
		options.DisabledExtensions.ToFrozenSet(StringComparer.Ordinal),
		options.VendorId,
		options.RemoveTemporaryDirectoriesOnClose,
		options.SwapSymbolicLinkPaths);
}
