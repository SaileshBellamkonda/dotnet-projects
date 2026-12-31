// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Parsing;

/// <summary>
/// The operators of one outermost expression or type, with those nested in it.
/// </summary>
internal sealed class OperatorCount
{
	private int _count;

	/// <summary>Counts an operator or step.</summary>
	/// <param name="parser">The parser.</param>
	/// <param name="at">Where the operator stands.</param>
	/// <returns><see langword="false"/> when it is one too many, which is reported.</returns>
	public bool Add(ref Parser parser, TextPosition at)
		=> ++_count <= parser.Limits.MaxExpressionOperators
			|| parser.Fail(DiagnosticCodes.GBLD0020, at, parser.Limits.MaxExpressionOperators.ToString(CultureInfo.InvariantCulture));
}
