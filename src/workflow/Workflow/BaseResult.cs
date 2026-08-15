// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Provides an abstract base class for all step result models with standardized output structure and extensible metadata support.
/// </summary>
/// <remarks>
/// <para>
/// This abstract record provides consistent serialization behavior across all step results in the solution. It carries a free-form
/// <see cref="AdditionalData"/> bag for optional metadata that has no strongly-typed property. The bag is written as a nested
/// <c>additionalData</c> JSON object and is restored when the result is read back; JSON members that the result type does not map are
/// not captured into it (they are ignored).
/// </para>
/// <para>
/// All concrete result classes should inherit from this base class and define their data using strongly-typed properties. This
/// ensures consistent serialization patterns and enables backward compatibility when step implementations evolve over time.
/// </para>
/// </remarks>
/// <seealso cref="BaseInput"/>
/// <seealso cref="StepBase{TInput, TResult}"/>
public abstract record BaseResult
{
	private Dictionary<string, object> _additionalData = [];

	/// <summary>
	/// Gets a free-form bag of additional values carried with the result, serialized as a nested <c>additionalData</c> JSON object.
	/// </summary>
	/// <value>
	/// A <see cref="Dictionary{TKey, TValue}"/> of the entries the result carries beyond its strongly-typed properties. Always initialized
	/// to an empty dictionary, never <see langword="null"/>: reading a payload that has no <c>additionalData</c> member leaves it empty,
	/// and setting it to <see langword="null"/> (which is what reading a JSON <c>null</c> does) also gives an empty dictionary.
	/// </value>
	/// <remarks>
	/// <para>
	/// The bag is always written as a nested <c>additionalData</c> object (<c>{}</c> when it is empty) and is populated again when the
	/// result is read, so entries a step put in survive the trip between the step and the workflow that consumes its result. The
	/// property is <see langword="init"/>-only so that the serializer can assign the bag it reads (a get-only dictionary is skipped on
	/// read, and <see cref="JsonObjectCreationHandling.Populate"/> is not supported on the positional records most results are).
	/// </para>
	/// <para>
	/// This is not extension data: a top-level JSON member that no property of the result type maps (for example one added by a newer
	/// step version) is ignored on read and is not captured here. Only the entries of the nested <c>additionalData</c> object end up in
	/// the bag.
	/// </para>
	/// <para>
	/// Values read back from JSON are <see cref="System.Text.Json.JsonElement"/> instances (the representation <see cref="System.Text.Json"/>
	/// gives a value typed <see cref="object"/>), not the .NET types that were put in; read them through the
	/// <see cref="System.Text.Json.JsonElement"/> accessors.
	/// </para>
	/// <para>
	/// Use this property for optional metadata, diagnostic information, timing data, or version-specific data that may not be
	/// relevant to all consumers of the step result.
	/// </para>
	/// </remarks>
	public Dictionary<string, object> AdditionalData
	{
		get => _additionalData;
		init => _additionalData = value ?? [];
	}
}
