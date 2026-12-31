// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A date and a time of day with a UTC offset.
/// </summary>
public sealed class LodeTimestamp : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="value">The instant and its offset.</param>
	public LodeTimestamp(DateTimeOffset value)
		: base(LodeKind.Timestamp)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The instant and its offset.</value>
	public DateTimeOffset Value { get; }
}
