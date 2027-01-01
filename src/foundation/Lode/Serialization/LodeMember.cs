// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Describes one member of a record or class.
/// </summary>
/// <typeparam name="T">The declaring type.</typeparam>
/// <param name="name">The key, the member name in camel case.</param>
/// <param name="info">Gets the metadata of the type of the member; it is called when first needed, so types may refer to each other.</param>
/// <param name="get">Gets the value of the member.</param>
/// <param name="isNullable">Whether the member accepts null.</param>
/// <param name="hasDefault">Whether the member has a default value that applies when its key is absent.</param>
/// <remarks>
/// <para>
/// Supports the code that the source generator emits. It is not for direct use.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class LodeMember<T>(string name, Func<LodeTypeInfo> info, Func<T, object?> get, bool isNullable = false, bool hasDefault = false)
{
	/// <summary>Gets the key.</summary>
	/// <value>The key.</value>
	public string Name { get; } = name;

	/// <summary>Gets a value indicating whether the member accepts null.</summary>
	/// <value>Whether it does.</value>
	public bool IsNullable { get; } = isNullable;

	/// <summary>Gets a value indicating whether the member has a default value.</summary>
	/// <value>Whether it has.</value>
	public bool HasDefault { get; } = hasDefault;

	internal Func<LodeTypeInfo> Info { get; } = info;

	internal Func<T, object?> Get { get; } = get;
}
