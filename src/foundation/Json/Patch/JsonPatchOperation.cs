// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;
using GoldBull.Json.Pointer;

namespace GoldBull.Json.Patch;

/// <summary>
/// One operation of a <see cref="JsonPatch"/>.
/// </summary>
/// <remarks>
/// <para>An operation is immutable and thread-safe.</para>
/// </remarks>
public sealed class JsonPatchOperation
{
	private readonly JsonNode? _value;

	internal JsonPatchOperation(JsonPatchOperationKind kind, JsonPointer path, JsonPointer? from, JsonNode? value)
	{
		Kind = kind;
		Path = path;
		From = from;
		_value = value;
	}

	/// <summary>
	/// Gets what the operation does.
	/// </summary>
	/// <value>The <c>op</c> member.</value>
	public JsonPatchOperationKind Kind { get; }

	/// <summary>
	/// Gets the location the operation works on.
	/// </summary>
	/// <value>The <c>path</c> member.</value>
	public JsonPointer Path { get; }

	/// <summary>
	/// Gets the location a value is moved or copied from.
	/// </summary>
	/// <value>The <c>from</c> member of <c>move</c> and <c>copy</c>, otherwise <see langword="null"/>.</value>
	public JsonPointer? From { get; }

	/// <summary>
	/// Gets the value of <c>add</c>, <c>replace</c> and <c>test</c>.
	/// </summary>
	/// <value>
	/// A new copy on every read, so changing it does not change the operation; <see langword="null"/> for a JSON <c>null</c>
	/// and for an operation without a value.
	/// </value>
	public JsonNode? Value => _value is null ? null : JsonCloner.Clone(_value);

	// The value itself, which nothing may change.
	internal JsonNode? StoredValue => _value;
}
