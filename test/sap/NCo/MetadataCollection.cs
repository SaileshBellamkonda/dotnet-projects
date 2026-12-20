// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// The test classes that build NCo metadata in memory. They run one after another, because NCo caches metadata in a dictionary that is not thread-safe.
/// </summary>
internal static class MetadataCollection
{
	/// <summary>The collection name.</summary>
	public const string NAME = "NCo metadata";
}
