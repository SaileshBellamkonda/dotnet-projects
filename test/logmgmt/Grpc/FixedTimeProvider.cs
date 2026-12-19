// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// A <see cref="TimeProvider"/> whose current time a test sets and moves.
/// </summary>
/// <param name="now">The current UTC time to start with.</param>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
	/// <summary>Gets or sets the current UTC time.</summary>
	public DateTimeOffset Now { get; set; } = now;

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow() => Now;
}
