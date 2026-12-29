// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Networks;

/// <summary>
/// Docker network driver.
/// </summary>
[PublicAPI]
public readonly record struct NetworkDriver
{
	/// <summary>
	/// Gets network driver bridge.
	/// </summary>
	[PublicAPI]
	public static readonly NetworkDriver Bridge = new("bridge");

	/// <summary>
	/// Gets network driver host.
	/// </summary>
	[PublicAPI]
	public static readonly NetworkDriver Host = new("host");

	/// <summary>
	/// Gets network driver nat.
	/// </summary>
	[PublicAPI]
	public static readonly NetworkDriver Nat = new("nat");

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
	public string Value { get; }
}
