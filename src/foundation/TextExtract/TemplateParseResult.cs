// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.TextExtract;

/// <summary>
/// The outcome of reading a template: the template when it is valid, and every diagnostic found.
/// </summary>
/// <remarks>
/// <para>
/// A template with any error diagnostic is rejected as a whole. Warnings and infos accompany a valid template. The type
/// is immutable and its equality is not part of the contract.
/// </para>
/// </remarks>
/// <seealso cref="TextExtractTemplate.Parse"/>
public sealed class TemplateParseResult
{
	/// <summary>
	/// Initializes a result.
	/// </summary>
	/// <param name="template">The template; <see langword="null"/> when the diagnostics hold an error.</param>
	/// <param name="diagnostics">The diagnostics in the order of the specification.</param>
	internal TemplateParseResult(TextExtractTemplate? template, IReadOnlyList<Diagnostic> diagnostics)
	{
		Template = template;
		Diagnostics = diagnostics;
	}

	/// <summary>
	/// Gets a value indicating whether the template was read without an error diagnostic.
	/// </summary>
	/// <value><see langword="true"/> exactly when <see cref="Template"/> is not <see langword="null"/>.</value>
	[MemberNotNullWhen(true, nameof(Template))]
	public bool Succeeded => Template is not null;

	/// <summary>
	/// Gets the compiled template.
	/// </summary>
	/// <value>The immutable template; <see langword="null"/> when <see cref="Succeeded"/> is <see langword="false"/>.</value>
	public TextExtractTemplate? Template { get; }

	/// <summary>
	/// Gets every diagnostic found while the template was read.
	/// </summary>
	/// <value>A read-only list sorted by line, then column, then code; only warnings and infos when the read succeeded.</value>
	public IReadOnlyList<Diagnostic> Diagnostics { get; }
}
