// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>A file system that describes what is at a path, or what a last link there leads to, in one step.</summary>
/// <remarks>Specification: draft-ietf-secsh-filexfer-02 section 6.8.</remarks>
internal interface ISshSftpDescribing
{
	/// <summary>Describes a path.</summary>
	/// <param name="path">The path.</param>
	/// <param name="followFinalLink">Whether a last link is followed.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the resolved path as the name, and the attributes.</returns>
	ValueTask<SshSftpEntry> DescribeAsync(string path, bool followFinalLink, CancellationToken cancellationToken);
}
