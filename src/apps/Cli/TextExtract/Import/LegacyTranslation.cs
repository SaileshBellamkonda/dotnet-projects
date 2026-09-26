// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// The outcome of translating one piece of legacy regular-expression text.
/// </summary>
/// <remarks>
/// <para>
/// The translation either failed on a reference (a misused dollar sign or an undeclared value), or it found an
/// untranslatable construct, or it produced text. A reference failure wins over a construct. The rewrites of
/// <c>{,m}</c> are listed so that the caller reports them only for a line that passes every check.
/// </para>
/// </remarks>
internal sealed class LegacyTranslation
{
	/// <summary>
	/// Initializes a translation.
	/// </summary>
	/// <param name="text">The translated text.</param>
	/// <param name="construct">The first untranslatable construct, or <see langword="null"/>.</param>
	/// <param name="failureCode">The code of the reference failure, or <see langword="null"/>.</param>
	/// <param name="failureName">The undeclared name of a <c>TX3026</c> failure, or <see langword="null"/>.</param>
	/// <param name="braceRewrites">The digits of every <c>{,m}</c> that was rewritten, in order.</param>
	internal LegacyTranslation(string text, string? construct, string? failureCode, string? failureName, IReadOnlyList<string> braceRewrites)
	{
		Text = text;
		Construct = construct;
		FailureCode = failureCode;
		FailureName = failureName;
		BraceRewrites = braceRewrites;
	}

	/// <summary>
	/// Gets the translated text; it is meaningful only when there is neither a failure nor a construct.
	/// </summary>
	internal string Text { get; }

	/// <summary>
	/// Gets the description of the first untranslatable construct.
	/// </summary>
	internal string? Construct { get; }

	/// <summary>
	/// Gets the code of the reference failure: <c>TX3025</c> or <c>TX3026</c>.
	/// </summary>
	internal string? FailureCode { get; }

	/// <summary>
	/// Gets the name that <c>TX3026</c> reports.
	/// </summary>
	internal string? FailureName { get; }

	/// <summary>
	/// Gets the digits of each <c>{,m}</c> that was rewritten to <c>{0,m}</c>.
	/// </summary>
	internal IReadOnlyList<string> BraceRewrites { get; }
}
