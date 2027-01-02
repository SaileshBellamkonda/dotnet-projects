// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Workflow.Store;

/// <summary>One published version of a workflow definition, as a store keeps it.</summary>
public sealed record WorkflowDefinitionVersion
{
	/// <summary>Gets the name of the definition.</summary>
	/// <value>The name of the definition.</value>
	public required string Name { get; init; }

	/// <summary>Gets the version, which the store assigns from 1.</summary>
	/// <value>The version, 1 or more.</value>
	public required int Version { get; init; }

	/// <summary>Gets the text that was published, or <see langword="null"/> where it was left out, as in a list.</summary>
	/// <value>The source text, or <see langword="null"/> where it was left out.</value>
	public string? Source { get; init; }

	/// <summary>Gets the format of <see cref="Source"/>.</summary>
	/// <value>The format of the source text.</value>
	public required WorkflowDefinitionSourceFormat SourceFormat { get; init; }

	/// <summary>Gets the canonical JSON of the definition, or <see langword="null"/> where it was left out, as in a list.</summary>
	/// <value>The canonical JSON text, or <see langword="null"/> where it was left out.</value>
	public string? Document { get; init; }

	/// <summary>Gets the SHA-256 of the canonical JSON, as <see cref="ComputeSha256"/> writes it.</summary>
	/// <value>64 lower case hexadecimal digits.</value>
	public required string Sha256 { get; init; }

	/// <summary>Gets when the version was published, in UTC.</summary>
	/// <value>The time of the publication, in UTC.</value>
	public required DateTime PublishedAt { get; init; }

	/// <summary>Gets who published the version.</summary>
	/// <value>
	/// The actor of the publication. When none was named, <see langword="null"/>, or what the store records in place of a
	/// name, as a database store records its login.
	/// </value>
	public string? PublishedBy { get; init; }

	/// <summary>Gets when the version was retired, in UTC, or <see langword="null"/> while it is not retired.</summary>
	/// <value>The time of the retirement, or <see langword="null"/>.</value>
	public DateTime? RetiredAt { get; init; }

	/// <summary>Computes the hash by which a document is recognised.</summary>
	/// <param name="document">The document.</param>
	/// <returns>The SHA-256 of the UTF-8 bytes of the document, as 64 lower case hexadecimal digits.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
	public static string ComputeSha256(string document)
	{
		ArgumentNullException.ThrowIfNull(document);

		return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(document)));
	}
}
