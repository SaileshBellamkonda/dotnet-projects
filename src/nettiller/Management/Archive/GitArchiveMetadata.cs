// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The members of a <see cref="ConfigArchiveEntry"/> that the Git archive keeps beside the text.
/// </summary>
internal sealed record GitArchiveMetadata
{
	public required string DeviceKey { get; init; }

	public string? Name { get; init; }

	public required ConfigSource Source { get; init; }

	public required string DeviceType { get; init; }

	public required string Sha256 { get; init; }

	public bool IsKeyedHash { get; init; }

	public required DateTimeOffset CapturedAt { get; init; }

	public string? Actor { get; init; }
}

/// <summary>
/// The serialization metadata of <see cref="GitArchiveMetadata"/>.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, WriteIndented = true)]
[JsonSerializable(typeof(GitArchiveMetadata))]
internal sealed partial class GitArchiveJsonContext : JsonSerializerContext;
