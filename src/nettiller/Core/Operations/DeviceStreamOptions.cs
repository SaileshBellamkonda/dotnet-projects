// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// How one stream buffers its events and how long it waits for them.
/// </summary>
[Experimental("GBNP0004", Message = "Operation streams are experimental and may change in a minor release.")]
public sealed record DeviceStreamOptions
{
	/// <summary>Gets the number of events the stream holds for a consumer that has not read them.</summary>
	/// <value>256 by default.</value>
	public int Capacity { get; init; } = 256;

	/// <summary>Gets what happens to an event that arrives while the buffer is full.</summary>
	/// <value><see cref="DeviceStreamOverflowPolicy.Fail"/> by default.</value>
	public DeviceStreamOverflowPolicy OverflowPolicy { get; init; }

	/// <summary>Gets how long the stream may go without an event before it fails.</summary>
	/// <value><see langword="null"/> (the default) for no limit.</value>
	public TimeSpan? IdleTimeout { get; init; }
}
