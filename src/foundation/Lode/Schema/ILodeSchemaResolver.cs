// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// Loads the schema that a <c>%schema</c> directive names.
/// </summary>
/// <remarks>
/// <para>
/// The author of the document chooses the reference, so a resolver holds an allow-list, and an empty list allows nothing.
/// None is registered by default. The caller checks a <c>sha256:</c> pin and applies the time limit, also to what a
/// resolver caches.
/// </para>
/// </remarks>
public interface ILodeSchemaResolver
{
	/// <summary>Loads one schema.</summary>
	/// <param name="reference">The reference as the document writes it, without its fragment.</param>
	/// <param name="documentSource">The path or address of the document, or <see langword="null"/> when it has none.</param>
	/// <param name="maxBytes">The most bytes that the schema may have; no more than one byte above it is read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the schema, or why there is none.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the operation is cancelled.</exception>
	ValueTask<LodeSchemaResolveResult> ResolveAsync(string reference, string? documentSource, int maxBytes, CancellationToken cancellationToken = default);
}
