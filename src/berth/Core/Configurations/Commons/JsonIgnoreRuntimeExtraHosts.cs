// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Commons;

/// <summary>
/// Excludes the port-forwarding extra host entry (host.gb-berth.internal)
/// from the reuse hash, its IP changes every test session, which would otherwise
/// make identical configurations appear different.
/// </summary>
internal sealed class JsonIgnoreRuntimeExtraHosts : JsonConverter<IEnumerable<string>>
{
	private const string PORT_FORWARDING_HOST_ENTRY = "host.gb-berth.internal:";

	public override IEnumerable<string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => JsonSerializer.Deserialize<IEnumerable<string>>(ref reader);

	public override void Write(Utf8JsonWriter writer, IEnumerable<string> value, JsonSerializerOptions options)
	{
		IOrderedEnumerable<string> extraHosts = value.Where(host => !host.StartsWith(PORT_FORWARDING_HOST_ENTRY, StringComparison.OrdinalIgnoreCase)).Order();
		JsonSerializer.Serialize(writer, extraHosts, options);
	}
}
