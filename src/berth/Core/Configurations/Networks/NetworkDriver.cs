// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using JetBrains.Annotations;

	/// <summary>
	/// Docker network driver.
	/// </summary>
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "The struct only carries a value to the engine; equality would add public API.")]
	[PublicAPI]
	public readonly struct NetworkDriver
	{
		/// <summary>
		/// Gets network driver bridge.
		/// </summary>
		[PublicAPI]
		public static readonly NetworkDriver Bridge = new NetworkDriver("bridge");

		/// <summary>
		/// Gets network driver host.
		/// </summary>
		[PublicAPI]
		public static readonly NetworkDriver Host = new NetworkDriver("host");

		/// <summary>
		/// Gets network driver nat.
		/// </summary>
		[PublicAPI]
		public static readonly NetworkDriver Nat = new NetworkDriver("nat");

		/// <summary>
		/// Initializes a new instance of the <see cref="NetworkDriver" /> struct.
		/// </summary>
		/// <param name="value">The network driver.</param>
		private NetworkDriver(string value)
		{
			Value = value;
		}

		/// <summary>
		/// Gets the string representation of the Docker network driver.
		/// </summary>
		[PublicAPI]
		[NotNull]
		public string Value { get; }
	}
}
