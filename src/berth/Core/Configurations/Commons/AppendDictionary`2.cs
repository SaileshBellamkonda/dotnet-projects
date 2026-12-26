// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Collections.Generic;

	using GoldBull.Berth.Builders;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents a composable dictionary that combines its elements by appending
	/// the elements of another dictionary with overwriting existing keys.
	/// </summary>
	/// <typeparam name="TKey">The type of keys in the dictionary.</typeparam>
	/// <typeparam name="TValue">The type of values in the dictionary.</typeparam>
	[PublicAPI]
	public sealed class AppendDictionary<TKey, TValue> : ComposableDictionary<TKey, TValue>
		where TKey : notnull
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="AppendDictionary{TKey,TValue}" /> class.
		/// </summary>
		/// <param name="dictionary">The dictionary whose elements are copied to the new dictionary.</param>
		public AppendDictionary(IReadOnlyDictionary<TKey, TValue>? dictionary)
			: base(dictionary)
		{
		}

		/// <inheritdoc />
		public override ComposableDictionary<TKey, TValue> Compose(IReadOnlyDictionary<TKey, TValue> other)
		{
			return new AppendDictionary<TKey, TValue>(BuildConfiguration.Combine(other, this));
		}
	}
}
