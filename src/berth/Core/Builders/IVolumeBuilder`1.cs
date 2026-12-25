// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using JetBrains.Annotations;

	/// <summary>
	/// A fluent Docker volume builder.
	/// </summary>
	/// <typeparam name="TBuilderEntity">The builder entity.</typeparam>
	[PublicAPI]
	public interface IVolumeBuilder<out TBuilderEntity>
	{
		/// <summary>
		/// Sets the name.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithName(string name);
	}
}
