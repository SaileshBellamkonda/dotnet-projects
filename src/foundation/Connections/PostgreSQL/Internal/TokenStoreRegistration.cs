// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.PostgreSQL.Internal;

/// <summary>What one registration of the store asked for, so that a second one with other settings is refused.</summary>
/// <param name="Namespace">The namespace.</param>
/// <param name="EncryptionKey">The reference of the current key.</param>
/// <param name="PreviousEncryptionKey">The reference of the previous key.</param>
/// <param name="DataSourceServiceKey">The key of the data source.</param>
internal sealed record TokenStoreRegistration(string Namespace, string EncryptionKey, string? PreviousEncryptionKey, string? DataSourceServiceKey);
