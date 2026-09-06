// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// A read-only reader of the named resources that make up one <see cref="TemplateVariant"/>, whatever the engine that reads them.
/// </summary>
/// <remarks>
/// <para>
/// The interface knows nothing of the format of the content: it lists the names of its resources and opens one of them as a stream, so a package can hand its content to an engine without a reference to that engine. An implementation
/// reads from memory, from the resources embedded in an assembly or from files, but it never reads with reflection. The names are the engine's to interpret; a source holds each name once.
/// </para>
/// <para>
/// A source is read at configuration time and when the engine builds its parser, possibly from several threads, so an implementation must be safe for concurrent calls and every call of <see cref="Open"/> returns a new stream that the
/// caller disposes.
/// </para>
/// </remarks>
public interface ITemplateSource
{
	/// <summary>Gets the names of the resources of the source.</summary>
	/// <value>The names, each once, in a stable order; empty when the source holds nothing.</value>
	IReadOnlyCollection<string> Names { get; }

	/// <summary>Opens one resource of the source for reading.</summary>
	/// <param name="name">The name of the resource, one of <see cref="Names"/>.</param>
	/// <returns>A new, readable stream of the content of the resource, positioned at its start; the caller disposes it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="FileNotFoundException">The source holds no resource of that name.</exception>
	Stream Open(string name);
}
