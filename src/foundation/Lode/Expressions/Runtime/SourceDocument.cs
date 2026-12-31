// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// A document that takes part in an evaluation.
/// </summary>
/// <param name="utf8">Its bytes.</param>
/// <param name="source">Its name, or <see langword="null"/>.</param>
/// <param name="parent">The document that imports it, or <see langword="null"/>.</param>
internal sealed class SourceDocument(ReadOnlyMemory<byte> utf8, string? source, SourceDocument? parent)
{
	/// <summary>Gets the name of the document.</summary>
	/// <value>What its diagnostics carry.</value>
	public string? Source { get; } = source;

	/// <summary>Gets the document that imports this one.</summary>
	/// <value><see langword="null"/> for the document that is evaluated.</value>
	public SourceDocument? Parent { get; } = parent;

	/// <summary>Gets the number of imports between this document and the one that is evaluated.</summary>
	/// <value>0 for that one.</value>
	public int Depth { get; } = parent is null ? 0 : parent.Depth + 1;

	/// <summary>Makes a diagnostic at a position of the document.</summary>
	/// <param name="code">A constant of <see cref="DiagnosticCodes"/>.</param>
	/// <param name="at">The position.</param>
	/// <param name="values">The values of the placeholders of the message.</param>
	/// <returns>The diagnostic.</returns>
	public LodeDiagnostic Report(string code, TextPosition at, params ReadOnlySpan<string> values)
		=> DiagnosticFactory.Create(code, at.Line, at.Column, at.Offset, Lexer.Excerpt(utf8.Span, at.Offset), Source, values);
}
