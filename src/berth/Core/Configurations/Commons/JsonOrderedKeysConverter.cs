// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Commons;

internal class JsonOrderedKeysConverter : JsonConverter<IReadOnlyDictionary<string, string>>
{
	public override bool CanConvert(Type typeToConvert) => typeof(IEnumerable<KeyValuePair<string, string>>).IsAssignableFrom(typeToConvert);

	public override IReadOnlyDictionary<string, string>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => JsonSerializer.Deserialize<IReadOnlyDictionary<string, string>>(ref reader);

	public override void Write(Utf8JsonWriter writer, IReadOnlyDictionary<string, string> value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();

		foreach (KeyValuePair<string, string> item in value.OrderBy(item => item.Key))
		{
			writer.WriteString(item.Key, item.Value);
		}

		writer.WriteEndObject();
	}
}
