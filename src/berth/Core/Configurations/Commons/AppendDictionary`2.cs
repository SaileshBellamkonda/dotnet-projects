// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Commons;

/// <summary>
/// Represents a composable dictionary that combines its elements by appending
/// the elements of another dictionary with overwriting existing keys.
/// </summary>
/// <typeparam name="TKey">The type of keys in the dictionary.</typeparam>
/// <typeparam name="TValue">The type of values in the dictionary.</typeparam>
/// <remarks>
/// Initializes a new instance of the <see cref="AppendDictionary{TKey,TValue}" /> class.
/// </remarks>
/// <param name="dictionary">The dictionary whose elements are copied to the new dictionary.</param>
[PublicAPI]
public sealed class AppendDictionary<TKey, TValue>(IReadOnlyDictionary<TKey, TValue>? dictionary) : ComposableDictionary<TKey, TValue>(dictionary)
	where TKey : notnull
{
	/// <inheritdoc />
	public override ComposableDictionary<TKey, TValue> Compose(IReadOnlyDictionary<TKey, TValue> other) => new AppendDictionary<TKey, TValue>(BuildConfiguration.Combine(other, this));
}
