// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// The engine's <see cref="System.Text.Json"/>-based <see cref="IPayloadSerializer"/> implementation, over
/// <see cref="WorkflowJson.Wire"/>/<see cref="WorkflowJson.WireIndented"/>.
/// </summary>
/// <remarks>
/// <see cref="Default"/> is the one instance used wherever no dependency-injection container supplies an
/// <see cref="IPayloadSerializer"/>, and always for the engine's own history events and message envelopes, which
/// are a fixed JSON wire format that no registered serializer may replace.
/// </remarks>
public sealed class JsonPayloadSerializer : IPayloadSerializer
{
	/// <summary>Gets the shared, stateless default instance.</summary>
	/// <value>A <see cref="JsonPayloadSerializer"/> that is safe to share across threads.</value>
	public static JsonPayloadSerializer Default { get; } = new();

	/// <inheritdoc/>
	public string? Serialize(object? value) => Serialize(value, formatted: false);

	/// <inheritdoc/>
	public string? Serialize(object? value, bool formatted)
		=> value switch
		{
			null => null,

			// Already serialized: stored verbatim, never re-encoded. Serializing it would produce a JSON string
			// LITERAL -- {"n":1} becoming "{\"n\":1}" -- and the corruption is silent, because the payload still
			// round-trips consistently and only fails when the workflow tries to read the shape it expected.
			// Formatting is deliberately ignored here: reformatting is re-encoding.
			PreSerializedPayload raw => raw.Text,

			_ => JsonSerializer.Serialize(value, value.GetType(), formatted ? WorkflowJson.WireIndented : WorkflowJson.Wire),
		};

	/// <inheritdoc/>
	public object? Deserialize(string? data, Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		return string.IsNullOrEmpty(data) ? null : JsonSerializer.Deserialize(data, type, WorkflowJson.Wire);
	}
}
