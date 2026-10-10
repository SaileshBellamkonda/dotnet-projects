// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// A value that is not a string and does not format itself, so a redactor has to go through its <see cref="object.ToString"/>.
/// </summary>
/// <param name="text">The text the value renders as.</param>
internal sealed class AddressValue(string text)
{
	/// <inheritdoc />
	public override string ToString() => text;
}
