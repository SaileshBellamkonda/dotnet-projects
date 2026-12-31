// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A signed length of time in ticks of 100 nanoseconds.
/// </summary>
public sealed class LodeDuration : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The length.</param>
	public LodeDuration(TimeSpan value)
		: base(LodeKind.Duration)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The length.</value>
	public TimeSpan Value { get; }
}
