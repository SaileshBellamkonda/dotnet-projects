// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Features;

/// <summary>
/// The seams of file transfer.
/// </summary>
/// <remarks>
/// <para>
/// The verbs that register against them come with the SFTP server and client packages. File transfer is off until one of
/// them turns it on.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshSftpFeatureSeams
{
	/// <summary>What gives a session of a server its files, exclusive.</summary>
	public const string FILE_SYSTEM = "sftp-file-system";

	/// <summary>Extensions of a server, keyed by the name they announce.</summary>
	public const string EXTENSION = "sftp-extension";

	/// <summary>The settings of the server.</summary>
	public const string SERVER_OPTIONS = "sftp-server-options";

	/// <summary>The settings of the client.</summary>
	public const string CLIENT_OPTIONS = "sftp-client-options";
}
