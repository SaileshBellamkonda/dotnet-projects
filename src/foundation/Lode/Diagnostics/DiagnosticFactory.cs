// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Diagnostics;

/// <summary>
/// Makes diagnostics from the catalogue of codes.
/// </summary>
internal static class DiagnosticFactory
{
	/// <summary>Gets the severity and the message template of a code.</summary>
	/// <param name="code">A constant of <see cref="DiagnosticCodes"/>.</param>
	/// <returns>The severity and the template, with its placeholders in angle brackets.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is no code of the catalogue.</exception>
	internal static (LodeDiagnosticSeverity Severity, string Template) Describe(string code)
		=> throw new NotImplementedException();
}
