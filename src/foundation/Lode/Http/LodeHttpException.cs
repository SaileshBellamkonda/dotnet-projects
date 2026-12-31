// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Lode.Http;

/// <summary>
/// A response that failed, or whose body could not be read or bound.
/// </summary>
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "Only the constructors that a failed response or a wrapped failure needs.")]
public sealed class LodeHttpException : HttpRequestException
{
	/// <summary>Initializes the exception.</summary>
	public LodeHttpException()
		=> Diagnostics = [];

	/// <summary>Initializes the exception with a message.</summary>
	/// <param name="message">The message.</param>
	public LodeHttpException(string message)
		: base(message)
		=> Diagnostics = [];

	/// <summary>Initializes the exception with a message and its cause.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public LodeHttpException(string message, Exception innerException)
		: base(message, innerException)
		=> Diagnostics = [];

	/// <summary>Initializes the exception of a response.</summary>
	/// <param name="message">The message.</param>
	/// <param name="statusCode">The status of the response.</param>
	/// <param name="diagnostics">The diagnostics of the response.</param>
	public LodeHttpException(string message, HttpStatusCode? statusCode, IReadOnlyList<LodeDiagnostic> diagnostics)
		: base(message, null, statusCode)
		=> Diagnostics = diagnostics;

	internal LodeHttpException(string message, HttpStatusCode? statusCode, Exception innerException)
		: base(message, innerException, statusCode)
		=> Diagnostics = [];

	/// <summary>Gets the diagnostics of the response.</summary>
	/// <value>The diagnostics, empty when the response gave none.</value>
	public IReadOnlyList<LodeDiagnostic> Diagnostics { get; }
}
