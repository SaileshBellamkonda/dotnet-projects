// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Pointer.Internal;

namespace GoldBull.Json.Pointer;

/// <summary>
/// A JSON Pointer as RFC 6901 defines it: a path to one value in a JSON document.
/// </summary>
/// <remarks>
/// <para>
/// A pointer is immutable and thread-safe. It holds its reference tokens unescaped, as <see cref="Segments"/>; two
/// pointers are equal when their tokens are equal by ordinal comparison.
/// </para>
/// <para>
/// A token names the member of an object whose name is the same code point by code point, also in a
/// <see cref="JsonObject"/> that was created with case-insensitive names: another casing does not match, and since such
/// an object cannot hold both casings, nothing is written under it.
/// </para>
/// <para>
/// The text of a pointer is never longer than <see cref="MaxLength"/> characters and holds no unpaired surrogate, so
/// every pointer also has a URI fragment form.
/// </para>
/// <para>Specification: RFC 6901.</para>
/// </remarks>
public sealed class JsonPointer : IEquatable<JsonPointer>
{
	private readonly string[] _segments;
	private readonly string _text;

	// The caller has checked the tokens and built the text from them.
	private JsonPointer(string[] segments, string text)
	{
		_segments = segments;
		_text = text;
		Segments = Array.AsReadOnly(segments);
	}

	/// <summary>
	/// Gets the longest pointer text that is accepted, in characters of the escaped form.
	/// </summary>
	/// <value>8,192.</value>
	public static int MaxLength => 8_192;

	/// <summary>
	/// Gets the pointer to the whole document.
	/// </summary>
	/// <value>The pointer without reference tokens, whose text is empty.</value>
	public static JsonPointer Root { get; } = new([], string.Empty);

	/// <summary>
	/// Gets the reference tokens of the pointer.
	/// </summary>
	/// <value>The unescaped tokens in order, as a read-only list; empty for the root.</value>
	public IReadOnlyList<string> Segments { get; }

	/// <summary>
	/// Gets a value indicating whether the pointer refers to the whole document.
	/// </summary>
	/// <value><see langword="true"/> when the pointer has no reference token.</value>
	public bool IsRoot => _segments.Length == 0;

	/// <summary>
	/// Gets the pointer to the value that contains the referenced one.
	/// </summary>
	/// <value>The pointer without its last token, or <see langword="null"/> for the root.</value>
	public JsonPointer? Parent
		=> IsRoot ? null : new(_segments[..^1], _text[.._text.LastIndexOf('/')]);

	/// <summary>
	/// Parses the string form of a pointer.
	/// </summary>
	/// <param name="text">The pointer text; empty for the whole document, otherwise starting with <c>/</c>.</param>
	/// <returns>The parsed pointer.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="JsonPointerException">Thrown when the text is not a pointer, holds an unpaired surrogate or is longer than <see cref="MaxLength"/>.</exception>
	public static JsonPointer Parse(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		string[] segments = PointerSyntax.Split(text);
		return segments.Length == 0 ? Root : new(segments, text);
	}

	/// <summary>
	/// Parses the string form of a pointer and reports failure without throwing.
	/// </summary>
	/// <param name="text">The pointer text.</param>
	/// <param name="result">The parsed pointer when the method returns <see langword="true"/>.</param>
	/// <param name="error">Why the text is not a pointer when the method returns <see langword="false"/>.</param>
	/// <returns><see langword="true"/> when the text is a pointer.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public static bool TryParse(string text, [NotNullWhen(true)] out JsonPointer? result, [NotNullWhen(false)] out JsonPointerException? error)
	{
		try
		{
			result = Parse(text);
			error = null;
			return true;
		}
		catch (JsonPointerException exception)
		{
			result = null;
			error = exception;
			return false;
		}
	}

	/// <summary>
	/// Parses the URI fragment form of a pointer, such as <c>#/a%20b</c>.
	/// </summary>
	/// <remarks>
	/// <para>A character that a fragment does not allow, written without percent-encoding, is taken as it is.</para>
	/// </remarks>
	/// <param name="fragment">The fragment including its leading <c>#</c>, with UTF-8 percent-encoding.</param>
	/// <returns>The parsed pointer.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="fragment"/> is <see langword="null"/>.</exception>
	/// <exception cref="JsonPointerException">Thrown when the fragment is not well formed or what it encodes is not an acceptable pointer.</exception>
	public static JsonPointer ParseUriFragment(string fragment)
	{
		ArgumentNullException.ThrowIfNull(fragment);
		return Parse(PointerSyntax.FromFragment(fragment));
	}

	/// <summary>
	/// Builds a pointer from unescaped reference tokens.
	/// </summary>
	/// <param name="segments">The tokens in order; none gives the root.</param>
	/// <returns>The pointer.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="segments"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a token is <see langword="null"/>.</exception>
	/// <exception cref="JsonPointerException">Thrown when a token holds an unpaired surrogate or the text would be longer than <see cref="MaxLength"/>.</exception>
	public static JsonPointer Create(IEnumerable<string> segments)
	{
		ArgumentNullException.ThrowIfNull(segments);
		List<string> tokens = [];
		StringBuilder text = new();
		foreach (string segment in segments)
		{
			if (segment is null)
			{
				throw new ArgumentException("A reference token cannot be null.", nameof(segments));
			}

			// The limit is checked token by token, so an endless sequence is refused too.
			PointerSyntax.Extend(text.Length, segment);
			text.Append('/').Append(PointerSyntax.Escape(segment));
			tokens.Add(segment);
		}

		return tokens.Count == 0 ? Root : new([.. tokens], text.ToString());
	}

	/// <summary>
	/// Returns a pointer with one more reference token.
	/// </summary>
	/// <param name="segment">The unescaped token.</param>
	/// <returns>A new pointer; this one is not changed.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="segment"/> is <see langword="null"/>.</exception>
	/// <exception cref="JsonPointerException">Thrown when the token holds an unpaired surrogate or the text would be longer than <see cref="MaxLength"/>.</exception>
	public JsonPointer Append(string segment)
	{
		ArgumentNullException.ThrowIfNull(segment);
		PointerSyntax.Extend(_text.Length, segment);
		return new([.. _segments, segment], $"{_text}/{PointerSyntax.Escape(segment)}");
	}

	/// <summary>
	/// Returns a pointer with one more reference token that is an array index.
	/// </summary>
	/// <param name="index">The zero-based index.</param>
	/// <returns>A new pointer; this one is not changed.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is negative.</exception>
	/// <exception cref="JsonPointerException">Thrown when the text would be longer than <see cref="MaxLength"/>.</exception>
	public JsonPointer Append(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		return Append(index.ToString(CultureInfo.InvariantCulture));
	}

	/// <summary>
	/// Returns the URI fragment form of the pointer.
	/// </summary>
	/// <returns><c>#</c> followed by the pointer text, with the characters a fragment does not allow percent-encoded as UTF-8.</returns>
	[SuppressMessage("Design", "CA1055:URI-like return values should not be strings", Justification = "A fragment alone is not a URI that System.Uri can hold.")]
	public string ToUriFragment()
		=> PointerSyntax.ToFragment(_text);

	/// <summary>
	/// Looks up the value the pointer refers to.
	/// </summary>
	/// <remarks>
	/// <para>An object that was parsed with a repeated member name cannot be read, so nothing is found in it.</para>
	/// </remarks>
	/// <param name="root">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The referenced node when the method returns <see langword="true"/>; <see langword="null"/> stands for a JSON <c>null</c>.</param>
	/// <returns><see langword="true"/> when the document has a value at this pointer.</returns>
	public bool TryGet(JsonNode? root, out JsonNode? value)
		=> PointerResolver.TryGet(root, _segments, _segments.Length, out value);

	/// <summary>
	/// Gets the value the pointer refers to.
	/// </summary>
	/// <param name="root">The document, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <returns>The referenced node, or <see langword="null"/> for a JSON <c>null</c>.</returns>
	/// <exception cref="JsonPointerException">Thrown when the document has no value at this pointer.</exception>
	public JsonNode? Get(JsonNode? root)
		=> TryGet(root, out JsonNode? value)
			? value
			: throw new JsonPointerException($"The document has no value at '{_text}'.");

	/// <summary>
	/// Replaces the referenced value, adds a missing object member or appends to an array, changing the document.
	/// </summary>
	/// <remarks>
	/// <para>
	/// An array is appended to when the last token is <c>-</c> or equals the array length. A value that already has a
	/// parent is cloned first.
	/// </para>
	/// </remarks>
	/// <param name="root">The document to change.</param>
	/// <param name="value">The value to set, or <see langword="null"/> for a JSON <c>null</c>.</param>
	/// <returns>
	/// <see langword="false"/>, with the document unchanged, for the root pointer, a missing or scalar parent, or a token
	/// that is not valid for the parent, and for a parent object that repeats a member name or, ignoring case, holds the name in
	/// another casing.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
	public bool TrySet(JsonNode root, JsonNode? value)
	{
		ArgumentNullException.ThrowIfNull(root);
		return PointerResolver.TrySet(root, this, value);
	}

	/// <summary>
	/// Removes the referenced object member or array item, changing the document.
	/// </summary>
	/// <param name="root">The document to change.</param>
	/// <returns><see langword="false"/> when there is nothing to remove or the pointer is the root.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
	public bool TryRemove(JsonNode root)
	{
		ArgumentNullException.ThrowIfNull(root);
		return PointerResolver.TryRemove(root, this);
	}

	/// <inheritdoc/>
	public bool Equals(JsonPointer? other)
		// Escaping is one to one, so equal texts mean equal tokens and the other way round.
		=> other is not null && string.Equals(_text, other._text, StringComparison.Ordinal);

	/// <inheritdoc/>
	public override bool Equals(object? obj)
		=> Equals(obj as JsonPointer);

	/// <inheritdoc/>
	public override int GetHashCode()
		=> string.GetHashCode(_text, StringComparison.Ordinal);

	/// <summary>
	/// Returns the string form of the pointer, with <c>~</c> escaped as <c>~0</c> and <c>/</c> as <c>~1</c>.
	/// </summary>
	/// <returns>The pointer text; empty for the root.</returns>
	public override string ToString()
		=> _text;

	/// <summary>
	/// Determines whether two pointers have the same reference tokens.
	/// </summary>
	/// <param name="left">The first pointer.</param>
	/// <param name="right">The second pointer.</param>
	/// <returns><see langword="true"/> when both are <see langword="null"/> or both are equal.</returns>
	public static bool operator ==(JsonPointer? left, JsonPointer? right)
		=> left is null ? right is null : left.Equals(right);

	/// <summary>
	/// Determines whether two pointers differ.
	/// </summary>
	/// <param name="left">The first pointer.</param>
	/// <param name="right">The second pointer.</param>
	/// <returns><see langword="true"/> when the pointers are not equal.</returns>
	public static bool operator !=(JsonPointer? left, JsonPointer? right)
		=> !(left == right);
}
