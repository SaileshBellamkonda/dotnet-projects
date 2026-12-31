// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A calendar date.
/// </summary>
public sealed class LodeDate : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The date.</param>
	public LodeDate(DateOnly value)
		: base(LodeKind.Date)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The date.</value>
	public DateOnly Value { get; }
}
