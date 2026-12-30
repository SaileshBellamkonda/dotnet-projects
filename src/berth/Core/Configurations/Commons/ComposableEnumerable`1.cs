// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using System.Collections;

namespace GoldBull.Berth.Configurations.Commons;

/// <summary>
/// Represents an immutable collection that defines a custom strategy for
/// composing its elements with those of another collection. This class is
/// intended to be inherited by implementations that specify how two collections
/// should be combined.
/// </summary>
/// <typeparam name="T">The type of the elements in the collection.</typeparam>
/// <remarks>
/// Initializes a new instance of the <see cref="ComposableEnumerable{T}" /> class.
/// </remarks>
/// <param name="collection">The collection of items. If <c>null</c>, an empty collection is used.</param>
[PublicAPI]
public abstract class ComposableEnumerable<T>(IEnumerable<T>? collection) : IEnumerable<T>
{
	private readonly IEnumerable<T> _collection = collection ?? [];

	/// <summary>
	/// Combines the current collection with the specified collection according to
	/// the composition strategy defined by the class.
	/// </summary>
	/// <remarks>
	/// The <paramref name="other" /> parameter corresponds to the previous builder
	/// configuration.
	/// </remarks>
	/// <param name="other">The incoming collection to compose with this collection.</param>
	/// <returns>A new <see cref="IEnumerable{T}" /> that contains the result of the composition.</returns>
	public abstract ComposableEnumerable<T> Compose(IEnumerable<T> other);

	/// <summary>
	/// Returns an enumerator that iterates through the collection.
	/// </summary>
	/// <returns>An enumerator for the current collection.</returns>
	public IEnumerator<T> GetEnumerator() => _collection.GetEnumerator();

	/// <summary>
	/// Returns an enumerator that iterates through the collection.
	/// </summary>
	/// <returns>An enumerator for the current collection.</returns>
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
