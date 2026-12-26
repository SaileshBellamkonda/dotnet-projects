// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using JetBrains.Annotations;

	/// <summary>
	/// Converts or maps the Testcontainers configuration to the official Docker configuration.
	/// </summary>
	/// <typeparam name="TSource">Testcontainers configuration type.</typeparam>
	/// <typeparam name="TTarget">Official Docker configuration type.</typeparam>
	internal abstract class BaseConverter<TSource, TTarget>
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="BaseConverter{TSource, TTarget}" /> class.
		/// </summary>
		/// <param name="name">Name of the converter.</param>
		protected BaseConverter(string name)
		{
			_ = name;
		}

		/// <summary>
		/// Converts or maps the Testcontainers configuration to the official Docker configuration.
		/// </summary>
		/// <param name="source">Testcontainers configuration.</param>
		/// <returns>Official Docker configuration.</returns>
		[CanBeNull]
		public abstract TTarget? Convert(TSource? source);
	}
}
