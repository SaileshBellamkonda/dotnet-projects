// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-13 section 9.1. The texts are fixed: what the system says can name paths of
// the host, and an inner exception would carry them into logs.
internal static class SshSftpDiskFailure
{
	public static SshSftpException Of(SshSftpStatusCode status) => new(status switch
	{
		SshSftpStatusCode.NoSuchFile => "There is no such file.",
		SshSftpStatusCode.PermissionDenied => "Permission was denied.",
		SshSftpStatusCode.OperationUnsupported => "The file system does not support the operation.",
		SshSftpStatusCode.FileAlreadyExists => "The file exists already.",
		SshSftpStatusCode.NotADirectory => "A part of the path is not a folder.",
		SshSftpStatusCode.FileIsADirectory => "The path names a folder.",
		SshSftpStatusCode.DirectoryNotEmpty => "The folder is not empty.",
		SshSftpStatusCode.LinkLoop => "The path goes through a link it may not follow.",
		SshSftpStatusCode.InvalidFilename => "The file name cannot be used.",
		SshSftpStatusCode.InvalidParameter => "A value cannot be used.",
		SshSftpStatusCode.NoSpaceOnFilesystem => "There is no space left.",
		SshSftpStatusCode.QuotaExceeded => "The quota is used up.",
		SshSftpStatusCode.WriteProtect => "The file system is read only.",
		_ => "The file operation failed.",
	})
	{ Status = status };

	public static SshSftpException Denied() => Of(SshSftpStatusCode.PermissionDenied);
}
