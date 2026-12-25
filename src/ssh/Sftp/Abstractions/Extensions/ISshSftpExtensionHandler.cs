// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Models;

namespace GoldBull.Ssh.Sftp.Extensions;

/// <summary>
/// An extension a package adds to the file transfer of a server.
/// </summary>
/// <remarks>
/// <para>
/// An extended request under its name, and a packet of a type it declares, reach it. A request nothing handles is
/// answered as unsupported. It is registered under the seam <c>SshSftpFeatureSeams.EXTENSION</c>, keyed by the name it
/// announces. An instance serves all sessions at once.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 8; draft-ietf-secsh-filexfer-13 section 4.3.
/// </para>
/// </remarks>
public interface ISshSftpExtensionHandler
{
	/// <summary>Gets what the server announces for the extension.</summary>
	/// <value>Its name, <c>name@domain</c>, and data. It does not change.</value>
	SshSftpExtension Announcement { get; }

	/// <summary>Gets the packet types of its own.</summary>
	/// <value>Numbers from 210 to 255; empty when it uses extended requests only. The list does not change.</value>
	IReadOnlyList<byte> PacketTypes { get; }

	/// <summary>Handles one request.</summary>
	/// <param name="request">The request and the session it came on. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the reply.</returns>
	/// <exception cref="SshSftpException">Thrown to answer with a status.</exception>
	ValueTask<SshSftpExtensionReply> HandleAsync(ISshSftpExtensionRequest request, CancellationToken cancellationToken = default);
}
