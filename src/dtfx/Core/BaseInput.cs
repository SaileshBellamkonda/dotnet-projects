// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Provides an abstract base class for all Durable Task Framework activity input models with standardized parameter handling and schema extensibility.
/// </summary>
/// <remarks>
/// <para>
/// This abstract record establishes a consistent contract for all activity inputs across the solution. It supports forward and
/// backward compatibility through the <see cref="AdditionalData"/> property, which automatically captures unmapped JSON properties
/// during deserialization.
/// </para>
/// <para>
/// All concrete input types should inherit from this base class and define their required parameters as strongly-typed properties.
/// This ensures consistent serialization behavior and enables version-tolerant data exchange in long-running workflows.
/// </para>
/// </remarks>
/// <seealso cref="BaseResult"/>
/// <seealso cref="ActivityBase{TInput, TResult}"/>
public abstract record BaseInput
{
	/// <summary>
	/// Gets additional data captured from unmapped JSON properties during deserialization.
	/// </summary>
	/// <value>
	/// A <see cref="Dictionary{TKey, TValue}"/> containing key-value pairs for JSON properties not mapped to strongly-typed properties.
	/// Always initialized to an empty dictionary, never <see langword="null"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// This property is automatically populated during JSON deserialization via the JsonExtensionData attribute. It captures any
	/// JSON properties that don't have corresponding strongly-typed properties on the input model, enabling forward compatibility
	/// when new properties are added in future versions.
	/// </para>
	/// <para>
	/// Use this property for optional parameters, feature flags, environment-specific data, or diagnostic information. Always
	/// validate and sanitize values before using them in business logic to prevent security issues.
	/// </para>
	/// </remarks>
	public Dictionary<string, object> AdditionalData { get; } = [];
}
