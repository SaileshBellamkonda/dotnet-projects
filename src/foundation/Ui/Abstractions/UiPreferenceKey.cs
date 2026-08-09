// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Ui;

/// <summary>
/// Names one preference of a user and says what type its value has.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>
/// <para>
/// A component declares its keys once, usually in static fields, and reads and writes them through
/// <see cref="IUiPreferenceStore"/>. The namespace and the name hold lower-case ASCII letters, digits and single hyphens
/// between them, at most 64 characters each, so that both can be part of a storage key and of a cookie name as they are.
/// </para>
/// <para>
/// A value that is not there reads as the default of <typeparamref name="T"/>. To tell a stored zero or
/// <see langword="false"/> from no value, use a nullable type such as <c>int?</c>.
/// </para>
/// </remarks>
public sealed class UiPreferenceKey<T>
{
	private const int MAX_SEGMENT_LENGTH = 64;

	/// <summary>
	/// Initializes a new instance of the <see cref="UiPreferenceKey{T}"/> class.
	/// </summary>
	/// <param name="keyNamespace">The module or component that owns the preference, such as <c>workflow</c>.</param>
	/// <param name="name">The name of the preference within its namespace.</param>
	/// <param name="typeInfo">The source-generated JSON metadata of <typeparamref name="T"/>.</param>
	/// <param name="serverVisible">Whether a server rendering the next page has to see the value.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="keyNamespace"/>, <paramref name="name"/> or <paramref name="typeInfo"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="keyNamespace"/> or <paramref name="name"/> is empty, too long, or holds anything else than
	/// lower-case ASCII letters, digits and single hyphens between them.
	/// </exception>
	public UiPreferenceKey(string keyNamespace, string name, JsonTypeInfo<T> typeInfo, bool serverVisible = false)
	{
		ThrowIfNotASegment(keyNamespace);
		ThrowIfNotASegment(name);
		ArgumentNullException.ThrowIfNull(typeInfo);

		Namespace = keyNamespace;
		Name = name;
		TypeInfo = typeInfo;
		ServerVisible = serverVisible;
		CookieName = $"ui.pref.{keyNamespace}.{name}";
	}

	/// <summary>Gets the module or component that owns the preference.</summary>
	/// <value>The first part of the key.</value>
	public string Namespace { get; }

	/// <summary>Gets the name of the preference within its namespace.</summary>
	/// <value>The second part of the key.</value>
	public string Name { get; }

	/// <summary>Gets the JSON metadata the value is written and read with.</summary>
	/// <value>The source-generated metadata of <typeparamref name="T"/>, so that no reflection is needed.</value>
	public JsonTypeInfo<T> TypeInfo { get; }

	/// <summary>Gets a value indicating whether a server rendering the next page has to see the value.</summary>
	/// <value>
	/// <see langword="true"/> when a store also keeps the value in the cookie <see cref="CookieName"/>, which limits its
	/// size to <see cref="IUiPreferenceStore.MAX_SERVER_VISIBLE_VALUE_LENGTH"/>; otherwise, <see langword="false"/>.
	/// </value>
	public bool ServerVisible { get; }

	/// <summary>Gets the name of the cookie of a server-visible preference.</summary>
	/// <value><c>ui.pref.</c>, the namespace, a dot and the name. No two keys share it, since neither part holds a dot.</value>
	public string CookieName { get; }

	private static void ThrowIfNotASegment(string value, [CallerArgumentExpression(nameof(value))] string? parameterName = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(value, parameterName);

		bool valid = value.Length <= MAX_SEGMENT_LENGTH
			&& value[0] != '-'
			&& value[^1] != '-'
			&& !value.Contains("--", StringComparison.Ordinal)
			&& value.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');

		if (!valid)
		{
			throw new ArgumentException(
				$"A part of a preference key holds lower-case ASCII letters, digits and single hyphens between them, at most {MAX_SEGMENT_LENGTH} characters.",
				parameterName);
		}
	}
}
