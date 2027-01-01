// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Problem details (RFC 9457) that carry diagnostics.
/// </summary>
public static class LodeProblemDetails
{
	/// <summary>Makes the response for the diagnostics of a failed operation.</summary>
	/// <param name="diagnostics">The diagnostics.</param>
	/// <returns>A response that sends the diagnostics of the request body, and only logs those of a fault of the server.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
	public static IResult FromDiagnostics(IReadOnlyList<LodeDiagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);
		int status = diagnostics.Any(IsServerFault) ? StatusCodes.Status500InternalServerError
			: diagnostics.Any(d => d.Code == DiagnosticCodes.GBLD0010) ? StatusCodes.Status413PayloadTooLarge
			: StatusCodes.Status400BadRequest;
		return new ProblemResult(status, diagnostics);
	}

	// A diagnostic of another document than the request body, or one that can name internal paths and addresses.
	private static bool IsServerFault(LodeDiagnostic diagnostic)
		=> diagnostic.Source is not null
			|| diagnostic.Code is DiagnosticCodes.GBLD0025 or DiagnosticCodes.GBLD0029 or DiagnosticCodes.GBLD0415
				or DiagnosticCodes.GBLD0511 or DiagnosticCodes.GBLD0512 or DiagnosticCodes.GBLD0513 or DiagnosticCodes.GBLD0514;
}
