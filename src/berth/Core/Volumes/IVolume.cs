// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Volumes;

/// <summary>
/// A volume instance.
/// </summary>
[PublicAPI]
public interface IVolume : IFutureResource, IAsyncDisposable
{
	/// <summary>
	/// Gets the name.
	/// </summary>
	/// <exception cref="InvalidOperationException">Volume has not been created.</exception>
	string Name { get; }
}
