// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.TextExtract;

/// <summary>
/// The outcome of creating a template set: the set when it is valid, and every diagnostic found.
/// </summary>
/// <remarks>
/// <para>
/// A set with any error diagnostic is rejected as a whole. Warnings accompany a valid set. The type is immutable and its
/// equality is not part of the contract.
/// </para>
/// </remarks>
/// <seealso cref="TemplateSet.Create"/>
public sealed class TemplateSetResult
{
	/// <summary>
	/// Initializes a result.
	/// </summary>
	/// <param name="set">The set; <see langword="null"/> when the diagnostics hold an error.</param>
	/// <param name="diagnostics">The diagnostics in the order of the specification.</param>
	internal TemplateSetResult(TemplateSet? set, IReadOnlyList<Diagnostic> diagnostics)
	{
		Set = set;
		Diagnostics = diagnostics;
	}

	/// <summary>
	/// Gets a value indicating whether the set was created without an error diagnostic.
	/// </summary>
	/// <value><see langword="true"/> exactly when <see cref="Set"/> is not <see langword="null"/>.</value>
	[MemberNotNullWhen(true, nameof(Set))]
	public bool Succeeded => Set is not null;

	/// <summary>
	/// Gets the template set.
	/// </summary>
	/// <value>The set; <see langword="null"/> when <see cref="Succeeded"/> is <see langword="false"/>.</value>
	public TemplateSet? Set { get; }

	/// <summary>
	/// Gets the diagnostics of the creation.
	/// </summary>
	/// <value>
	/// A read-only list in template order; each diagnostic is positioned at 0:0 and names its template in
	/// <see cref="Diagnostic.Source"/> when the set was created with names.
	/// </value>
	public IReadOnlyList<Diagnostic> Diagnostics { get; }
}
