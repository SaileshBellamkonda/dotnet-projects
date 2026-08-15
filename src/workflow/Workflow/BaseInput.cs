// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Provides an abstract base class for all step input models with standardized parameter handling and schema extensibility.
/// </summary>
/// <remarks>
/// <para>
/// This abstract record establishes a consistent contract for all step inputs across the solution. It carries a free-form
/// <see cref="AdditionalData"/> bag for optional values that have no strongly-typed property. The bag is written as a nested
/// <c>additionalData</c> JSON object and is restored when the input is read back; JSON members that the input type does not map are
/// not captured into it (they are ignored).
/// </para>
/// <para>
/// All concrete input types should inherit from this base class and define their required parameters as strongly-typed properties.
/// This ensures consistent serialization behavior and enables version-tolerant data exchange in long-running workflows.
/// </para>
/// </remarks>
/// <seealso cref="BaseResult"/>
/// <seealso cref="StepBase{TInput, TResult}"/>
public abstract record BaseInput
{
	private Dictionary<string, object> _additionalData = [];

	/// <summary>
	/// Gets a free-form bag of additional values carried with the input, serialized as a nested <c>additionalData</c> JSON object.
	/// </summary>
	/// <value>
	/// A <see cref="Dictionary{TKey, TValue}"/> of the entries the input carries beyond its strongly-typed properties. Always initialized
	/// to an empty dictionary, never <see langword="null"/>: reading a payload that has no <c>additionalData</c> member leaves it empty,
	/// and setting it to <see langword="null"/> (which is what reading a JSON <c>null</c> does) also gives an empty dictionary.
	/// </value>
	/// <remarks>
	/// <para>
	/// The bag is always written as a nested <c>additionalData</c> object (<c>{}</c> when it is empty) and is populated again when the
	/// input is read, so entries survive the trip between the code that writes the input and the code that reads it. The property is
	/// <see langword="init"/>-only so that the serializer can assign the bag it reads (a get-only dictionary is skipped on read, and
	/// <see cref="JsonObjectCreationHandling.Populate"/> is not supported on the positional records most inputs are).
	/// </para>
	/// <para>
	/// This is not extension data: a top-level JSON member that no property of the input type maps (for example one added by a newer
	/// writer) is ignored on read and is not captured here. Only the entries of the nested <c>additionalData</c> object end up in the
	/// bag.
	/// </para>
	/// <para>
	/// Values read back from JSON are <see cref="System.Text.Json.JsonElement"/> instances (the representation <see cref="System.Text.Json"/>
	/// gives a value typed <see cref="object"/>), not the .NET types that were put in; read them through the
	/// <see cref="System.Text.Json.JsonElement"/> accessors.
	/// </para>
	/// <para>
	/// Use this property for optional parameters, feature flags, environment-specific data, or diagnostic information. Always
	/// validate and sanitize values before using them in business logic to prevent security issues.
	/// </para>
	/// </remarks>
	public Dictionary<string, object> AdditionalData
	{
		get => _additionalData;
		init => _additionalData = value ?? [];
	}
}
