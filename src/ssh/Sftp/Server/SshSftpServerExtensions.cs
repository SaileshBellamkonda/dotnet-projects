// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>What one session serves beyond the requests of the protocol.</summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 8.
/// </para>
/// </remarks>
internal sealed class SshSftpServerExtensions(IReadOnlySet<string> builtIn, IReadOnlyList<(string Name, ISshSftpExtensionHandler Handler)> added)
{
	/// <summary>Gets the built-in extensions that are neither removed nor switched off.</summary>
	public IReadOnlySet<string> BuiltIn => builtIn;

	/// <summary>Gets the extensions that were added, each under its name.</summary>
	public IReadOnlyList<(string Name, ISshSftpExtensionHandler Handler)> Added => added;

	public ISshSftpExtensionHandler? Named(string name) => added.FirstOrDefault(extension => extension.Name == name).Handler;

	/// <summary>Finds the extension that has a packet type of its own.</summary>
	public ISshSftpExtensionHandler? OfType(byte type) => added.FirstOrDefault(extension => extension.Handler.PacketTypes.Contains(type)).Handler;
}
