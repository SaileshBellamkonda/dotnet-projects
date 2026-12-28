// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The input of the <c>Http/GraphQL</c> step, which posts one GraphQL operation.</summary>
/// <param name="Connection">The name of an <c>http</c> connection.</param>
/// <param name="Query">The GraphQL document, which holds the query or the mutation.</param>
/// <param name="Variables">The values of the variables of the operation, or <see langword="null"/> for none.</param>
/// <param name="OperationName">The operation to run, needed when <paramref name="Query"/> holds more than one.</param>
/// <param name="Path">The path below the address of the connection, which may hold a query. A full address is refused.</param>
/// <param name="Headers">Request headers, with the same ones refused as in <see cref="HttpSendRequestV1"/>.</param>
/// <remarks>The input is kept in the history of the run, so it must hold no secret.</remarks>
public sealed record HttpGraphQLRequestV1(
	[ConnectionName("http")] string Connection,
	string Query,
	JsonObject? Variables = null,
	string? OperationName = null,
	string Path = "",
	IReadOnlyDictionary<string, string>? Headers = null)
{
	/// <summary>Gets the time limit of the request.</summary>
	/// <value>A positive time, or <see langword="null"/> for the limit of the connection.</value>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the key that lets a service recognize a repeated mutation.</summary>
	/// <value>With a key the connection may repeat the request; set it only for a service that honours it.</value>
	public string? IdempotencyKey { get; init; }

	/// <summary>Gets a value indicating whether an answer with GraphQL errors is returned instead of failing the step.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowErrors { get; init; }

	/// <summary>Gets the most bytes to download.</summary>
	/// <value>A positive number that lowers the limit of the connection, or <see langword="null"/>.</value>
	public int? MaxResponseBytes { get; init; }
}
