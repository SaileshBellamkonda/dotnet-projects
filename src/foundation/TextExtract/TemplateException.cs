// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The exception thrown when a template that has errors is read with <see cref="TextExtractTemplate.ParseOrThrow"/>.
/// </summary>
/// <remarks>
/// <para>
/// The exception carries every diagnostic of the failed read in <see cref="Diagnostics"/>, and its message is the text
/// of the first error. The three standard exception constructors exist because the repository analyzers require them;
/// they leave <see cref="Diagnostics"/> empty.
/// </para>
/// </remarks>
public sealed class TemplateException : Exception
{
	/// <summary>
	/// Initializes an exception with no diagnostics and the default message.
	/// </summary>
	public TemplateException()
	{
		Diagnostics = [];
	}

	/// <summary>
	/// Initializes an exception with no diagnostics and a message.
	/// </summary>
	/// <param name="message">The message that describes the error.</param>
	public TemplateException(string message)
		: base(message)
	{
		Diagnostics = [];
	}

	/// <summary>
	/// Initializes an exception with no diagnostics, a message and the exception that caused it.
	/// </summary>
	/// <param name="message">The message that describes the error.</param>
	/// <param name="innerException">The exception that is the cause of this exception.</param>
	public TemplateException(string message, Exception innerException)
		: base(message, innerException)
	{
		Diagnostics = [];
	}

	/// <summary>
	/// Initializes an exception from the diagnostics of a failed read.
	/// </summary>
	/// <param name="diagnostics">The diagnostics; the list must hold at least one error.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="diagnostics"/> holds no error.</exception>
	public TemplateException(IReadOnlyList<Diagnostic> diagnostics)
		: base(CreateMessage(diagnostics))
	{
		Diagnostic[] copy = [.. diagnostics];
		Diagnostics = Array.AsReadOnly(copy);
	}

	/// <summary>
	/// Gets the diagnostics of the failed read.
	/// </summary>
	/// <value>A read-only list; empty when the exception was created with one of the standard constructors.</value>
	public IReadOnlyList<Diagnostic> Diagnostics { get; }

	private static string CreateMessage(IReadOnlyList<Diagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);

		foreach (Diagnostic diagnostic in diagnostics)
		{
			if (diagnostic.Severity == DiagnosticSeverity.Error)
			{
				return diagnostic.ToString();
			}
		}

		throw new ArgumentException("The diagnostics must hold at least one error.", nameof(diagnostics));
	}
}
