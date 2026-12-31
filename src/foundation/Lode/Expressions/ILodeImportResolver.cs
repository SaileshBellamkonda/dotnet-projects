// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions;

/// <summary>
/// Loads the documents that <c>import</c> entries name.
/// </summary>
/// <remarks>
/// <para>
/// A resolver holds an allow-list, and an empty list allows nothing.
/// </para>
/// </remarks>
public interface ILodeImportResolver
{
	/// <summary>Loads one document.</summary>
	/// <param name="reference">The reference as the document writes it.</param>
	/// <param name="importingSource">The name of the document that imports, or <see langword="null"/> when it has none.</param>
	/// <param name="maxBytes">
	/// The most bytes that the evaluator accepts for this document; no more than one byte above it is read. A resolver that
	/// finds more returns the bytes that it read, which the evaluator refuses.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the document, or why there is none.</returns>
	ValueTask<LodeImportResult> ResolveAsync(string reference, string? importingSource, int maxBytes, CancellationToken cancellationToken = default);
}
