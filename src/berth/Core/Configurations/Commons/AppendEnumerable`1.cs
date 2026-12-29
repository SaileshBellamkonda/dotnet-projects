// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Commons;

/// <summary>
/// Represents a composable collection that combines its elements by appending
/// the elements of another collection.
/// </summary>
/// <typeparam name="T">The type of elements in the collection.</typeparam>
/// <remarks>
/// Initializes a new instance of the <see cref="AppendEnumerable{T}" /> class.
/// </remarks>
/// <param name="collection">The collection of items. If <c>null</c>, an empty collection is used.</param>
[PublicAPI]
public sealed class AppendEnumerable<T>(IEnumerable<T> collection) : ComposableEnumerable<T>(collection)
{
	/// <inheritdoc />
	public override ComposableEnumerable<T> Compose(IEnumerable<T> other) => new AppendEnumerable<T>(BuildConfiguration.Combine(other, this));
}
