// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// What a staged upload did with the permissions of the file it replaced, when it was moved into place
/// (see <see cref="FileTransferCommandSet.CommitStagedFileAsync"/>).
/// </summary>
/// <remarks>
/// A staged file is a new file, sent with the SCP header mode <c>0600</c> (owner only). Moving it over a destination would therefore give the destination
/// that mode: an executable would stop being executable and a file that other accounts read would stop being readable by them, so the platform copies the permission bits of the destination onto
/// the staged file first, best effort.
/// Only <see cref="Unknown"/>, <see cref="Restricted"/>, and <see cref="Failed"/> are worth a log entry; none of them fails the transfer.
/// </remarks>
public enum StagedFilePermissions
{
	/// <summary>The device did not report what became of the permissions (the step printed no recognizable answer); the staged file has whatever mode it had.</summary>
	Unknown = 0,

	/// <summary>Nothing to preserve: the destination did not exist, so the file has the mode it was sent with (or the platform does not manage permissions).</summary>
	Default = 1,

	/// <summary>The permission bits (read, write, execute of owner, group, others) of the replaced file were copied to the new file; setuid, setgid, and sticky bits are never copied.</summary>
	Copied = 2,

	/// <summary>The permissions of the replaced file could not be read, so the new file was set to owner only (<c>0600</c>) instead of keeping the mode the server created it with.</summary>
	Restricted = 3,

	/// <summary>The permissions could not be set at all: the new file keeps the mode the server created it with, which may differ from the mode of the file it replaced.</summary>
	Failed = 4,
}
