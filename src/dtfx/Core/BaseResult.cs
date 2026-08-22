// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Provides an abstract base class for all Durable Task Framework activity result models with standardized output structure and extensible metadata support.
/// </summary>
/// <remarks>
/// <para>
/// This abstract record provides consistent serialization behavior across all activity results in the solution. It automatically
/// handles unknown JSON properties through the <see cref="AdditionalData"/> property, which captures unmapped properties during
/// deserialization for version tolerance.
/// </para>
/// <para>
/// All concrete result classes should inherit from this base class and define their data using strongly-typed properties. This
/// ensures consistent serialization patterns and enables backward compatibility when activity implementations evolve over time.
/// </para>
/// </remarks>
/// <seealso cref="BaseInput"/>
/// <seealso cref="ActivityBase{TInput, TResult}"/>
public abstract record BaseResult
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
	/// JSON properties that don't have corresponding strongly-typed properties on the result model, enabling backward compatibility
	/// when orchestrations consume results from newer activity versions.
	/// </para>
	/// <para>
	/// Use this property for optional metadata, diagnostic information, timing data, or version-specific data that may not be
	/// relevant to all consumers of the activity result.
	/// </para>
	/// </remarks>
	public Dictionary<string, object> AdditionalData { get; } = [];
}
