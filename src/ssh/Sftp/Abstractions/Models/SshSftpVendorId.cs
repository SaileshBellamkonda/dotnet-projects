// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// The product a peer says it is.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-extensions-00 section 2.
/// </para>
/// </remarks>
public sealed class SshSftpVendorId
{
	/// <summary>Gets the vendor.</summary>
	/// <value>A name.</value>
	public required string VendorName { get; init; }

	/// <summary>Gets the product.</summary>
	/// <value>A name.</value>
	public required string ProductName { get; init; }

	/// <summary>Gets the version of the product.</summary>
	/// <value>A version.</value>
	public required string ProductVersion { get; init; }

	/// <summary>Gets the build of the product.</summary>
	/// <value>A number.</value>
	public ulong BuildNumber { get; init; }
}
