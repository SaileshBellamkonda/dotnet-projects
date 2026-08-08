// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.TextExtract;

/// <summary>
/// The outcome of looking up a platform and a command in a template library: the matching entry, the template set built
/// from it, and the diagnostics of loading its templates.
/// </summary>
/// <remarks>
/// <para>
/// A lookup that found an entry always returns a result, also when a template of the entry is missing or does not parse,
/// so that a caller can report why. The diagnostics are produced per template name of the entry in the order written: the
/// unknown-template error (TX2014) for a name the template source lacks, the failed-template error (TX2015) followed by
/// the template's own diagnostics for a template that does not parse, and the template's own warnings and infos for a
/// template that parsed. Each carries the template name in <see cref="Diagnostic.Source"/>. When every template parsed,
/// the diagnostics of the set (TX2002 to TX2004) follow. A successful lookup can therefore carry diagnostics; callers that
/// only care about failure test <see cref="Succeeded"/>. The type is immutable and its equality is not part of the
/// contract.
/// </para>
/// </remarks>
/// <seealso cref="TemplateLibrary.Find"/>
public sealed class LibraryLookup
{
	/// <summary>
	/// Initializes a lookup result.
	/// </summary>
	/// <param name="entry">The matching catalog entry.</param>
	/// <param name="set">The template set; <see langword="null"/> when a template was missing or invalid or the set was rejected.</param>
	/// <param name="diagnostics">The diagnostics in the order of the specification.</param>
	internal LibraryLookup(CatalogEntry entry, TemplateSet? set, IReadOnlyList<Diagnostic> diagnostics)
	{
		Entry = entry;
		Set = set;
		Diagnostics = diagnostics;
	}

	/// <summary>
	/// Gets a value indicating whether the template set was built.
	/// </summary>
	/// <value><see langword="true"/> exactly when <see cref="Set"/> is not <see langword="null"/>.</value>
	[MemberNotNullWhen(true, nameof(Set))]
	public bool Succeeded => Set is not null;

	/// <summary>
	/// Gets the catalog entry that matched.
	/// </summary>
	/// <value>The first entry of the catalog whose patterns match the platform and the command.</value>
	public CatalogEntry Entry { get; }

	/// <summary>
	/// Gets the template set built from the templates of the entry.
	/// </summary>
	/// <value>
	/// The set, named by the template names of the entry joined with a colon; <see langword="null"/> when
	/// <see cref="Succeeded"/> is <see langword="false"/>.
	/// </value>
	public TemplateSet? Set { get; }

	/// <summary>
	/// Gets the diagnostics of loading the templates and building the set.
	/// </summary>
	/// <value>A read-only list in production order, not sorted by position.</value>
	public IReadOnlyList<Diagnostic> Diagnostics { get; }
}
