// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using GoldBull.Berth.Configurations;

	using JetBrains.Annotations;

	/// <summary>
	/// A fluent Docker network builder.
	/// </summary>
	/// <typeparam name="TBuilderEntity">The builder entity.</typeparam>
	[PublicAPI]
	public interface INetworkBuilder<out TBuilderEntity>
	{
		/// <summary>
		/// Sets the name.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithName(string name);

		/// <summary>
		/// Sets the driver.
		/// </summary>
		/// <param name="driver">The driver.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithDriver(NetworkDriver driver);

		/// <summary>
		/// Sets the network option.
		/// </summary>
		/// <param name="name">The network option name.</param>
		/// <param name="value">The network option value.</param>
		/// <returns>A configured instance of <typeparamref name="TBuilderEntity" />.</returns>
		[PublicAPI]
		TBuilderEntity WithOption(string name, string value);
	}
}
