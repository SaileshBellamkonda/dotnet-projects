// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Workflow.Store;

/// <summary>One published version of a connector, as a store keeps it.</summary>
public sealed record WorkflowConnectorVersion
{
	/// <summary>Gets the name of the connector.</summary>
	/// <value>The name of the connector.</value>
	public required string Name { get; init; }

	/// <summary>Gets the version, from 1.</summary>
	/// <value>The version, 1 or more.</value>
	public required int Version { get; init; }

	/// <summary>Gets where the version stands.</summary>
	/// <value>The status at the time the version was read.</value>
	public required WorkflowConnectorStatus Status { get; init; }

	/// <summary>Gets the SHA-256 of the document, as <see cref="ComputeSha256"/> writes it.</summary>
	/// <value>64 lower case hexadecimal digits.</value>
	public required string Sha256 { get; init; }

	/// <summary>
	/// Gets the document, exactly as it was published, or <see langword="null"/> where it was left out: in a list, in the
	/// answer to a publication or a change of status, and in a read that named the SHA-256 the version has.
	/// </summary>
	/// <value>The text of the document, or <see langword="null"/> where it was left out.</value>
	public string? Document { get; init; }

	/// <summary>Gets when the version was published, in UTC.</summary>
	/// <value>The time of the publication, in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets who published the version.</summary>
	/// <value>
	/// The actor of the publication. When none was named, <see langword="null"/>, or what the store records in place of a
	/// name, as a database store records its login.
	/// </value>
	public string? CreatedBy { get; init; }

	/// <summary>Gets when the status last changed, or when the version was published if it never did, in UTC.</summary>
	/// <value>The time of the last change, in UTC.</value>
	public required DateTime UpdatedAt { get; init; }

	/// <summary>Gets who last changed the status, or published the version if the status never changed.</summary>
	/// <value>As <see cref="CreatedBy"/>.</value>
	public string? UpdatedBy { get; init; }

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
