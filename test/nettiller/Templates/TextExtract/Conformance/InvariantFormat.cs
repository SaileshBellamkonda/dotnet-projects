// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Writes numbers into the messages of the conformance tests with the invariant culture.
/// </summary>
internal static class InvariantFormat
{
	/// <summary>Writes a number.</summary>
	/// <param name="value">The number.</param>
	/// <returns>The digits of the number, culture independent.</returns>
	internal static string Inv(int value) => value.ToString(CultureInfo.InvariantCulture);
}
