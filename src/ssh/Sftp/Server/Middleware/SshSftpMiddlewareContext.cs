// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Sftp.Server.Middleware;

/// <summary>
/// One use of a path by a client of the SFTP server, which the path policies allowed.
/// </summary>
/// <remarks>
/// <para>
/// A middleware runs for it once for each judgement the path policies get, after they and the approval allowed it and
/// before it is recorded. Reads and writes on an open file are not judged again. Refusing it, by not calling
/// <c>next</c>, answers the client with a permission denied.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSftpMiddlewareContext : SshServerContext
{
	/// <summary>Gets the user who uses the path.</summary>
	/// <value>The authenticated user, as the path policies are told.</value>
	public required SshAuthenticatedUser User { get; init; }

	/// <summary>Gets how the path is used.</summary>
	/// <value>The operation the path policies were asked about.</value>
	public required SshPathOperation Operation { get; init; }

	/// <summary>Gets the path that is used.</summary>
	/// <value>The path as the file system resolved it. It is untrusted.</value>
	public required string Path { get; init; }
}
