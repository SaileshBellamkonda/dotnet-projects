// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Serialization.Attributes;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The base class of serializer metadata; the source generator writes the derived part of a partial class that lists its
/// root types with <see cref="LodeSerializableAttribute"/>.
/// </summary>
/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
public abstract class LodeSerializerContext(LodeSerializerOptions? options = null)
{
	/// <summary>Gets the options of the context.</summary>
	/// <value>The options.</value>
	public LodeSerializerOptions Options { get; } = options ?? new LodeSerializerOptions();

	/// <summary>Gets the metadata of a type.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The metadata, or <see langword="null"/> when the context does not list the type.</returns>
	public abstract LodeTypeInfo? GetTypeInfo(Type type);

	/// <summary>Gets the metadata of a type.</summary>
	/// <typeparam name="T">The type.</typeparam>
	/// <returns>The metadata, or <see langword="null"/> when the context does not list the type.</returns>
	public LodeTypeInfo<T>? GetTypeInfo<T>()
		=> GetTypeInfo(typeof(T)) as LodeTypeInfo<T>;

	/// <summary>Says whether a registry of the program holds a tag.</summary>
	/// <param name="tag">The tag, without <c>@</c>.</param>
	/// <returns><see langword="false"/> by default.</returns>
	protected internal virtual bool IsRegisteredTag(string tag)
		=> false;
}
