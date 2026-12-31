// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// The first error of an evaluation, which ends it.
/// </summary>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "The evaluator throws and catches it itself.")]
internal sealed class EvaluationException : Exception
{
	/// <summary>Initializes the exception without a diagnostic.</summary>
	public EvaluationException()
	{
	}

	/// <summary>Initializes the exception with a message.</summary>
	/// <param name="message">The message.</param>
	public EvaluationException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes the exception with a message and a cause.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public EvaluationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes the exception of a diagnostic.</summary>
	/// <param name="diagnostic">The error.</param>
	public EvaluationException(LodeDiagnostic diagnostic)
		: base(diagnostic.Message)
		=> Diagnostic = diagnostic;

	/// <summary>Gets the error.</summary>
	/// <value>The diagnostic.</value>
	public LodeDiagnostic Diagnostic { get; }
}
