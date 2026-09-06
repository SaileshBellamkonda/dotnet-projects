// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// A canonical, versioned and hashed form of a parsed document, to store and compare later: two documents have equal snapshots exactly when <see cref="StructuredDiff"/> finds no difference between them under the same options.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="CanonicalJson"/> is the document in canonical form version 1: object members in ordinal order, no insignificant white space, numbers written from their value alone (<c>1</c>, <c>1.0</c> and <c>1e0</c> all become
/// <c>1</c>, a negative zero becomes <c>0</c>, and a number is never passed through a floating-point type, so a 64-bit counter keeps every digit), strings escaped by the default JSON encoder (every non-ASCII and HTML-sensitive
/// character becomes an upper-case <c>\uXXXX</c> escape), and the JSON null as <c>null</c>. Members that the options leave out are not written. Lists keep their order, are sorted by the text of their elements when
/// the options make them unordered, or, when a key entry selects them, hold the keyed rows sorted by key (rows with the same key in document order) followed by the unkeyed rows in document order. The form is not RFC 8785 and not
/// reproducible by an external canonicalizer; it is reproducible by this type. A string with an unpaired surrogate, which only a tree built in code can hold, is written as the replacement character U+FFFD, so the snapshot cannot tell it from that character: the
/// statement that two documents have equal snapshots exactly when their comparison is empty holds for strings that are valid UTF-16.
/// </para>
/// <para>
/// <see cref="Sha256"/> is the SHA-256 of the UTF-8 bytes of <see cref="CanonicalJson"/> in upper-case hexadecimal, or, for <see cref="CreateKeyed"/>, its HMAC-SHA256 under a key. A plain hash of a document that holds secrets is an
/// oracle: anyone who sees the hash can test a guess offline. The keyed form closes it, as <see cref="ConfigHash"/> does for configurations. <see cref="Version"/> is stored beside the hash and is not part of it. Two snapshots compare
/// only when they have the same version, the same kind of hash (and key), and were made with the same options; the options are not stored.
/// </para>
/// <para>
/// <see cref="ToString"/> never prints <see cref="CanonicalJson"/>, so a snapshot that is logged by accident leaks no document. <see cref="CanonicalJson"/> itself holds the document (minus the excluded members): store it with the
/// care the document needs, or keep the hash alone.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record StructuredSnapshot
{
	/// <summary>The version of the canonical form that <see cref="Create"/> and <see cref="CreateKeyed"/> write.</summary>
	public const int CURRENT_VERSION = 1;

	/// <summary>Gets the version of the canonical form.</summary>
	/// <value>The version that wrote <see cref="CanonicalJson"/>; <see cref="CURRENT_VERSION"/> for a snapshot made by this library version.</value>
	public required int Version { get; init; }

	/// <summary>Gets the document in canonical form.</summary>
	/// <value>JSON text without insignificant white space, after the exclusions of the options. Contains the document's values: it can hold secrets.</value>
	public required string CanonicalJson { get; init; }

	/// <summary>Gets the hash of the canonical form.</summary>
	/// <value>
	/// The 64-character upper-case hexadecimal SHA-256 of the UTF-8 bytes of <see cref="CanonicalJson"/>, or its HMAC-SHA256 when <see cref="IsKeyedHash"/> is <see langword="true"/>. A keyed snapshot carries no plain digest.
	/// </value>
	public required string Sha256 { get; init; }

	/// <summary>Gets whether <see cref="Sha256"/> is a keyed hash.</summary>
	/// <value><see langword="false"/> by default: a plain SHA-256. Only hashes of the same kind (and, when keyed, made with the same key) can be compared.</value>
	public bool IsKeyedHash { get; init; }

	/// <summary>Creates the snapshot of a document.</summary>
	/// <param name="document">The document; <see langword="null"/> is the JSON null. It is never changed.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The snapshot, with a plain SHA-256.</returns>
	/// <exception cref="ArgumentException">An option is out of range or malformed (the parameter name is <c>options</c>), or the document holds a number that is not a valid JSON number.</exception>
	/// <exception cref="InvalidOperationException">The document is nested deeper than 1,000 levels.</exception>
	public static StructuredSnapshot Create(JsonNode? document, StructuredDiffOptions? options = null)
	{
		string canonical = WriteCanonical(document, ResolvedOptions.From(options));
		return new StructuredSnapshot { Version = CURRENT_VERSION, CanonicalJson = canonical, Sha256 = ConfigHash.Compute(canonical) };
	}

	/// <summary>Creates the snapshot of a document with a keyed hash (HMAC-SHA256).</summary>
	/// <param name="document">The document; <see langword="null"/> is the JSON null. It is never changed.</param>
	/// <param name="key">The key, at least <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> bytes. It is only read: no copy is kept, and the caller may clear it afterwards.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The snapshot, with <see cref="IsKeyedHash"/> set and an HMAC-SHA256 in <see cref="Sha256"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="key"/> is shorter than <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> bytes (the message is fixed text and never carries the key), an option is out of range or malformed, or the document holds a number that is not a valid JSON number.</exception>
	/// <exception cref="InvalidOperationException">The document is nested deeper than 1,000 levels.</exception>
	public static StructuredSnapshot CreateKeyed(JsonNode? document, ReadOnlySpan<byte> key, StructuredDiffOptions? options = null)
	{
		ConfigHash.ThrowIfKeyTooShort(key);
		string canonical = WriteCanonical(document, ResolvedOptions.From(options));
		return new StructuredSnapshot { Version = CURRENT_VERSION, CanonicalJson = canonical, Sha256 = ConfigHash.ComputeKeyed(canonical, key), IsKeyedHash = true };
	}

	/// <summary>Reads the document back from the canonical form.</summary>
	/// <returns>A new tree on every call, equal to the document the snapshot was made from (without the excluded members), so a stored snapshot can be compared with a fresh document by <see cref="StructuredDiff"/>; <see langword="null"/> for the JSON null.</returns>
	/// <exception cref="JsonException"><see cref="CanonicalJson"/> is not valid JSON, which a snapshot made by this library never is.</exception>
	public JsonNode? ToNode()
		=> JsonNode.Parse(CanonicalJson, nodeOptions: null, documentOptions: new JsonDocumentOptions { MaxDepth = CanonicalWriter.MAX_DEPTH });

	/// <summary>Returns a description of the snapshot that does not contain the document.</summary>
	/// <returns>The version, the length of the canonical form, the kind of the hash and the hash.</returns>
	public override string ToString()
		=> string.Create(CultureInfo.InvariantCulture, $"StructuredSnapshot {{ Version = {Version}, Length = {CanonicalJson.Length}, IsKeyedHash = {IsKeyedHash}, Sha256 = {Sha256} }}");

	private static string WriteCanonical(JsonNode? document, ResolvedOptions resolved)
	{
		JsonNode? effective = Pruner.Apply(document, resolved);
		using CanonicalWriter writer = new(resolved);
		return writer.ToText(effective, PathNode.Root);
	}
}
