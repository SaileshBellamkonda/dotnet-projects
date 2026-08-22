// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>The service key of a data source a store takes beside its main one.</summary>
/// <param name="Purpose">What the data source is for.</param>
/// <param name="ServiceKey">The service key of the store it belongs to, or <see langword="null"/>.</param>
internal sealed record StoreDataSourceKey(string Purpose, string? ServiceKey)
{
	/// <summary>The data source of the <c>LISTEN</c> connections.</summary>
	internal const string LISTENER = "listener";

	/// <summary>The data source of the partition maintenance statements.</summary>
	internal const string MAINTENANCE = "maintenance";
}
