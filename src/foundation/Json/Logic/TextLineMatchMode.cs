// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Specifies how a line of text is compared with the value of a line filter such as
/// <see cref="JsonLogicTextTransforms.ExcludeLines(string?, TextLineMatchMode, string, string?)"/>.
/// </summary>
/// <remarks>
/// <para>
/// The four literal modes (<see cref="StartsWith"/>, <see cref="EndsWith"/>, <see cref="Contains"/> and <see cref="Equals"/>) use ordinal
/// string comparison against the trimmed line and need no regular-expression knowledge. <see cref="Regex"/> matches the raw line with a
/// linear-time regular expression, so <c>^</c> and <c>$</c> anchor the line and the caller controls the whitespace.
/// </para>
/// </remarks>
public enum TextLineMatchMode
{
	/// <summary>The value is a regular expression that is matched against the raw line.</summary>
	Regex = 0,

	/// <summary>The trimmed line starts with the value.</summary>
	StartsWith = 1,

	/// <summary>The trimmed line ends with the value.</summary>
	EndsWith = 2,

	/// <summary>The trimmed line contains the value.</summary>
	Contains = 3,

	/// <summary>The trimmed line is equal to the value.</summary>
	Equals = 4,
}
