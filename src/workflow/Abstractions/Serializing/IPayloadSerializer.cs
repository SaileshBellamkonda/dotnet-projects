// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Converts workflow, step and entity payload values (input, output, custom status, entity state and replies) to
/// and from their persisted wire-text representation.
/// </summary>
/// <remarks>
/// <para>
/// This abstraction is STJ-only. <see cref="JsonPayloadSerializer"/> is the engine's default implementation.
/// </para>
/// <para>
/// <strong>What it serializes.</strong> Only <em>user payloads</em>: the values authored code hands to the engine
/// and reads back. The engine's own history events, message envelopes, failure details and entity status tokens
/// are a fixed wire format and never pass through this interface, so an implementation cannot corrupt a store by
/// choosing a different text format for payloads.
/// </para>
/// <para>
/// <strong>How to plug one in.</strong> Register an implementation as a singleton
/// (<c>services.AddSingleton&lt;IPayloadSerializer, MySerializer&gt;()</c>) before or after the workflow worker
/// and client registrations; the registration wins in either order. The registered instance reaches
/// <c>WorkflowBase</c>, <c>StepBase</c> and <c>EntityBase</c> (unless a derived class passes its own to the base
/// constructor), <c>MethodStep</c> and the client. Keyed workers and clients share the non-keyed instance.
/// </para>
/// <para>
/// <strong>Contract.</strong>
/// <list type="bullet">
///   <item><description>A <see langword="null"/> value serializes to <see langword="null"/>, and <see langword="null"/>
///   or empty text deserializes to <see langword="null"/>.</description></item>
///   <item><description>A <see langword="null"/> <c>type</c> argument to
///   <see cref="Deserialize(string?, Type)"/> throws <see cref="ArgumentNullException"/>.</description></item>
///   <item><description>A top-level <see cref="PreSerializedPayload"/> is returned as its
///   <see cref="PreSerializedPayload.Text"/> unchanged (and never re-encoded or reformatted). The client unwraps
///   one before calling the serializer, so an implementation normally never sees it, but one that does must pass
///   it through.</description></item>
///   <item><description>The implementation must be thread-safe and keep no state between calls: a single instance
///   is resolved from the root provider and shared by every worker and client. Scoped and transient lifetimes
///   are not supported.</description></item>
///   <item><description>The text must be <strong>JSON</strong> wherever the engine or a library reads it:
///   <c>MethodStep</c> parses its argument array with <see cref="System.Text.Json.Nodes.JsonNode"/>, the REST API
///   stores caller-supplied JSON verbatim, and the data and HTTP step libraries expect a
///   <see cref="System.Text.Json.JsonElement"/>.</description></item>
/// </list>
/// </para>
/// <para>
/// <strong>Changing it later.</strong> Payload text carries no format marker. Replacing the serializer on a store
/// that already holds payloads leaves the old strings readable only by the previous serializer.
/// </para>
/// </remarks>
/// <seealso cref="JsonPayloadSerializer"/>
/// <seealso cref="PreSerializedPayload"/>
public interface IPayloadSerializer
{
	/// <summary>Serializes <paramref name="value"/> to its compact wire-text representation.</summary>
	/// <param name="value">The value to serialize, or <see langword="null"/>.</param>
	/// <returns>The serialized text, or <see langword="null"/> if <paramref name="value"/> is <see langword="null"/>.</returns>
	string? Serialize(object? value);

	/// <summary>Serializes <paramref name="value"/> to its wire-text representation.</summary>
	/// <param name="value">The value to serialize, or <see langword="null"/>.</param>
	/// <param name="formatted">Whether to produce human-readable, indented output.</param>
	/// <returns>The serialized text, or <see langword="null"/> if <paramref name="value"/> is <see langword="null"/>.</returns>
	string? Serialize(object? value, bool formatted);

	/// <summary>Deserializes <paramref name="data"/> into an instance of <paramref name="type"/>.</summary>
	/// <param name="data">The wire-text representation to deserialize, or <see langword="null"/>/empty.</param>
	/// <param name="type">The type to deserialize into.</param>
	/// <returns>The deserialized instance, or <see langword="null"/> if <paramref name="data"/> is <see langword="null"/> or empty.</returns>
	object? Deserialize(string? data, Type type);
}
