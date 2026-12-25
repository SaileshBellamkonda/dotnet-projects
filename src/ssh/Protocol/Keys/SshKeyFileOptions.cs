// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The bounds on reading a key file.</summary>
/// <remarks>Specification: RFC 4716 section 3.3; RFC 7468 section 11.</remarks>
public sealed class SshKeyFileOptions
{
	/// <summary>Gets or sets the largest file to read.</summary>
	/// <value>In bytes; 1 MiB by default. A larger file is rejected before it is decoded.</value>
	public int MaximumFileSize { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets the largest PBKDF2 iteration count to accept in an encrypted private key.</summary>
	/// <value>10000000 by default. A larger count is rejected before any key is derived.</value>
	// Gap KEY-G12.
	public int MaximumIterations { get; set; } = 10_000_000;
}
