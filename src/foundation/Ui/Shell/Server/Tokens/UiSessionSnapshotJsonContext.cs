// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// The source-generated JSON metadata of what the distributed cache stores: a snapshot, and the list of identifiers of a
/// provider session.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(UiSessionSnapshot))]
[JsonSerializable(typeof(Dictionary<string, DateTimeOffset>))]
internal sealed partial class UiSessionSnapshotJsonContext : JsonSerializerContext;
