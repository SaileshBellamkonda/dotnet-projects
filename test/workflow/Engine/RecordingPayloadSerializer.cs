// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// An <see cref="IPayloadSerializer"/> that writes the engine's JSON, records every call it receives, and throws on
/// any call that touches a type it was told is off limits.
/// </summary>
/// <remarks>
/// <para>
/// Used both as the "was my serializer used" probe and as the hostile serializer of the envelope-isolation tests:
/// the engine's own history events and message envelopes are a fixed wire format, so a serializer registered by the
/// host must never be asked to (de)serialize a <see cref="WorkflowEvent"/> or a <see cref="WorkflowMessage"/>.
/// Constructed with those two types as the forbidden set, any such call throws <see cref="InvalidOperationException"/>,
/// which in a real worker run surfaces as a claim that is never checkpointed.
/// </para>
/// <para>
/// It delegates to <see cref="JsonPayloadSerializer.Default"/> so the payload text stays JSON, as the engine's
/// <c>MethodStep</c> and REST layers require of any serializer.
/// </para>
/// </remarks>
/// <param name="forbiddenTypes">The types whose (de)serialization must never reach this serializer, including any type assignable to them.</param>
internal sealed class RecordingPayloadSerializer(params Type[] forbiddenTypes) : IPayloadSerializer
{
	private const string SERIALIZE = "Serialize";

	private const string DESERIALIZE = "Deserialize";

	private readonly ConcurrentQueue<(string Operation, Type Type)> _calls = new();

	/// <summary>Gets a serializer that rejects the engine's own events and message envelopes.</summary>
	/// <returns>A new <see cref="RecordingPayloadSerializer"/> forbidding <see cref="WorkflowEvent"/> and <see cref="WorkflowMessage"/>.</returns>
	public static RecordingPayloadSerializer RejectingEnvelopes() => new(typeof(WorkflowEvent), typeof(WorkflowMessage));

	/// <summary>Gets every call received so far, in arrival order.</summary>
	public IReadOnlyList<(string Operation, Type Type)> Calls => [.. _calls];

	/// <summary>Gets how many times a value of exactly the given type was serialized.</summary>
	/// <param name="type">The runtime type of the serialized value.</param>
	/// <returns>The number of <c>Serialize</c> calls for it.</returns>
	public int SerializeCount(Type type) => _calls.Count(call => call.Operation == SERIALIZE && call.Type == type);

	/// <summary>Gets how many times the given type was requested from <see cref="Deserialize"/>.</summary>
	/// <param name="type">The requested type.</param>
	/// <returns>The number of <c>Deserialize</c> calls for it.</returns>
	public int DeserializeCount(Type type) => _calls.Count(call => call.Operation == DESERIALIZE && call.Type == type);

	/// <inheritdoc/>
	public string? Serialize(object? value) => Serialize(value, formatted: false);

	/// <inheritdoc/>
	public string? Serialize(object? value, bool formatted)
	{
		if (value is not null)
		{
			Record(SERIALIZE, value.GetType());
		}

		return JsonPayloadSerializer.Default.Serialize(value, formatted);
	}

	/// <inheritdoc/>
	public object? Deserialize(string? data, Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		Record(DESERIALIZE, type);
		return JsonPayloadSerializer.Default.Deserialize(data, type);
	}

	private void Record(string operation, Type type)
	{
		_calls.Enqueue((operation, type));

		foreach (Type forbidden in forbiddenTypes)
		{
			if (forbidden.IsAssignableFrom(type))
			{
				throw new InvalidOperationException($"{operation} was asked to handle the engine-owned type '{type.Name}', which no payload serializer may ever touch.");
			}
		}
	}
}
