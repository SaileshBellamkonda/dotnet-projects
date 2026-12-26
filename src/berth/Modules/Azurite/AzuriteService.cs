// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Azurite;

/// <summary>
/// An Azurite service.
/// </summary>
internal readonly record struct AzuriteService
{
	/// <summary>
	/// Gets the Blob service.
	/// </summary>
	public static readonly AzuriteService Blob = new AzuriteService("blob");

	/// <summary>
	/// Gets the Queue service.
	/// </summary>
	public static readonly AzuriteService Queue = new AzuriteService("queue");

	/// <summary>
	/// Gets the Table service.
	/// </summary>
	public static readonly AzuriteService Table = new AzuriteService("table");

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteService" /> struct.
	/// </summary>
	/// <param name="identifier">The identifier.</param>
	private AzuriteService(string identifier)
	{
		_ = identifier;
	}
}
