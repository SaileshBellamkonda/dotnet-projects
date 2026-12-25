// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using System.Text.Json.Serialization;

	[JsonSerializable(typeof(DockerConfig.DockerContextMeta))]
	internal partial class SourceGenerationContext : JsonSerializerContext;
}
