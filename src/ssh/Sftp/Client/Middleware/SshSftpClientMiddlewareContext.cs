// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Middleware;

namespace GoldBull.Ssh.Sftp.Client.Middleware;

/// <summary>
/// One file operation an SFTP client is about to carry out.
/// </summary>
/// <remarks>
/// <para>
/// A middleware runs for it once for each operation of the client, before the first packet of it: once for a whole
/// download or upload of a file, and for each file of a folder transfer, besides what the transfer does to folders and
/// names. Getting and setting the attributes of an open file and locking and unlocking a range of it are asked about
/// too, with the path the file was opened by; its reads, writes and close are not, as the open covers them. Refusing
/// an operation, by not calling <c>next</c>, fails the call without sending anything.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSftpClientMiddlewareContext : SshClientContext
{
	/// <summary>Gets what is about to be done.</summary>
	/// <value>The operation.</value>
	public required SshSftpClientOperation Operation { get; init; }

	/// <summary>Gets the path of the server that is used.</summary>
	/// <value>The path as the caller gave it; for a link the path of the link. <see langword="null"/> when the operation has none.</value>
	public string? Path { get; init; }

	/// <summary>Gets the second path of an operation that has one.</summary>
	/// <value>
	/// The new name of a rename, what a link leads to, or the copy that is made; otherwise <see langword="null"/>.
	/// </value>
	public string? TargetPath { get; init; }

	/// <summary>Gets the name of the extension of a request the application sends itself.</summary>
	/// <value><see langword="null"/> for every other operation.</value>
	public string? ExtensionName { get; init; }
}
