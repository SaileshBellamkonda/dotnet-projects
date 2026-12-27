// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>A serializer of a host that writes each value as a JSON string that holds its JSON.</summary>
/// <remarks>The default serializer cannot read that as the types of a workflow. Step arguments stay a JSON array, as the engine requires.</remarks>
internal sealed class StringifyingSerializer : IPayloadSerializer
{
	public string? Serialize(object? value) => value switch
	{
		null => null,
		object?[] arguments => $"[{string.Join(',', arguments.Select(argument => Serialize(argument) ?? "null"))}]",
		_ => JsonPayloadSerializer.Default.Serialize(JsonPayloadSerializer.Default.Serialize(value)),
	};

	public string? Serialize(object? value, bool formatted) => Serialize(value);

	public object? Deserialize(string? data, Type type)
		=> string.IsNullOrEmpty(data)
			? null
			: JsonPayloadSerializer.Default.Deserialize((string?)JsonPayloadSerializer.Default.Deserialize(data, typeof(string)), type);
}
