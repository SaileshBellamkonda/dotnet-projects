// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Reads the results of a template provider.
/// </summary>
internal static class TemplateResultRules
{
	/// <summary>Tells whether a provider answered that it does not know a template.</summary>
	/// <param name="result">The result of <see cref="ITextExtractTemplateProvider.GetTemplate"/>.</param>
	/// <returns>
	/// <see langword="true"/> for the failed result with the single diagnostic <see cref="DiagnosticCodes.TX2014"/>, which is how the engine says that the source lacks the name or the name is outside
	/// the template-name syntax; <see langword="false"/> for a template that parsed and for one that has errors of its own.
	/// </returns>
	internal static bool IsNotKnown(TemplateParseResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		return !result.Succeeded
			&& result.Diagnostics.Count == 1
			&& string.Equals(result.Diagnostics[0].Code, DiagnosticCodes.TX2014, StringComparison.Ordinal);
	}
}
