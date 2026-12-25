// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing;

/// <summary>One piece of a stream that an in-memory connection handed to its reader.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshTestDelivery
{
	/// <summary>Gets the direction.</summary>
	/// <value>Which side sent the bytes.</value>
	public required SshTestDirection Direction { get; init; }

	/// <summary>Gets the size.</summary>
	/// <value>The number of bytes.</value>
	public required int Length { get; init; }

	/// <summary>Gets how long the piece was held back.</summary>
	/// <value>Zero without a delay.</value>
	public required TimeSpan Delay { get; init; }
}
