// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing;

/// <summary>How an in-memory connection treats the bytes. With the defaults it passes them on unchanged and at once.</summary>
/// <remarks>
/// <para>
/// A seed makes the random sizes and delays of two runs of the same script the same.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTestLinkOptions
{
	/// <summary>Gets or sets the largest piece a read gets.</summary>
	/// <value>A number of bytes; <see langword="null"/>, the default, for no limit.</value>
	public int? FragmentSize { get; set; }

	/// <summary>Gets or sets how long bytes are held back.</summary>
	/// <value>Zero by default.</value>
	public TimeSpan Delay { get; set; }

	/// <summary>Gets or sets the seed of random sizes and delays.</summary>
	/// <value>
	/// When set, each piece has a size from 1 to <see cref="FragmentSize"/> and a delay up to <see cref="Delay"/>.
	/// <see langword="null"/>, the default, for exactly the two values.
	/// </value>
	public int? Seed { get; set; }

	/// <summary>Gets or sets after how many bytes of the client the connection is lost.</summary>
	/// <value>The server receives exactly this many; <see langword="null"/>, the default, for never.</value>
	public long? CutClientToServerAfter { get; set; }

	/// <summary>Gets or sets the clock that delays run on.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;
}
