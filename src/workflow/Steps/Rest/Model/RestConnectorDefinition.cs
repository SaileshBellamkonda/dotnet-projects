// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Steps.Rest.Internal;

namespace GoldBull.Workflow.Steps.Rest.Model;

/// <summary>One version of a REST connector, read from a JSON document.</summary>
/// <remarks>
/// Two definitions are equal when their documents are, whatever the order of the members. A definition that <see cref="Load"/>
/// returns has passed every check.
/// </remarks>
public sealed record RestConnectorDefinition
{
	/// <summary>Gets the format version of the document.</summary>
	/// <value>Always 1.</value>
	public required int Format { get; init; }

	/// <summary>Gets the name of the connector.</summary>
	/// <value>Up to 64 letters, digits, <c>-</c> and <c>_</c>.</value>
	public required string Name { get; init; }

	/// <summary>Gets the version of the connector.</summary>
	/// <value>A number from 1.</value>
	public required int Version { get; init; }

	/// <summary>Gets the title shown to people.</summary>
	/// <value>Up to 100 characters, or <see langword="null"/>.</value>
	public string? Title { get; init; }

	/// <summary>Gets the description shown to people.</summary>
	/// <value>Up to 1000 characters, or <see langword="null"/>.</value>
	public string? Description { get; init; }

	/// <summary>Gets the type a connection must have to run the operations.</summary>
	/// <value>Always <c>http</c>.</value>
	public required string ConnectionType { get; init; }

	/// <summary>Gets the operations by name.</summary>
	/// <value>At least one operation.</value>
	public required IReadOnlyDictionary<string, RestOperationDefinition> Operations { get; init; }

	/// <summary>Reads and checks a connector document.</summary>
	/// <param name="stream">The UTF-8 text of the document. It is read to its end and not disposed.</param>
	/// <returns>The definition.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
	/// <exception cref="RestConnectorDefinitionException">Thrown when the document is too large, is not valid JSON or breaks a rule of the format.</exception>
	public static RestConnectorDefinition Load(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream);
		return RestConnectorReader.Read(stream);
	}

	/// <summary>Determines whether two definitions describe the same document.</summary>
	/// <param name="other">The definition to compare with, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when every member is equal.</returns>
	public bool Equals(RestConnectorDefinition? other)
	{
		if (other is null)
		{
			return false;
		}

		using JsonDocument mine = JsonDocument.Parse(ToUtf8Bytes());
		using JsonDocument theirs = JsonDocument.Parse(other.ToUtf8Bytes());
		return JsonElement.DeepEquals(mine.RootElement, theirs.RootElement);
	}

	/// <inheritdoc/>
	public override int GetHashCode() => HashCode.Combine(Name, Version, Operations.Count);

	internal byte[] ToUtf8Bytes() => RestConnectorReader.Write(this);
}
