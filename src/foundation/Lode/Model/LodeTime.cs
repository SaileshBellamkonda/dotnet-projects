// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A time of day without offset.
/// </summary>
public sealed class LodeTime : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The time.</param>
	public LodeTime(TimeOnly value)
		: base(LodeKind.Time)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The time.</value>
	public TimeOnly Value { get; }
}
