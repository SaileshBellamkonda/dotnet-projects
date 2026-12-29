// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Rest.Model;

/// <summary>One method and path of a connector.</summary>
public sealed record RestOperationDefinition
{
	/// <summary>Gets the label shown to people.</summary>
	/// <value>Up to 100 characters, or <see langword="null"/>.</value>
	public string? Label { get; init; }

	/// <summary>Gets the description shown to people.</summary>
	/// <value>Up to 1000 characters, or <see langword="null"/>.</value>
	public string? Description { get; init; }

	/// <summary>Gets the HTTP method.</summary>
	/// <value><c>GET</c>, <c>HEAD</c>, <c>POST</c>, <c>PUT</c>, <c>PATCH</c>, <c>DELETE</c> or <c>OPTIONS</c>.</value>
	public required string Method { get; init; }

	/// <summary>Gets the path below the base address of the connection.</summary>
	/// <value>A relative path in which <c>{argument}</c> stands for an argument.</value>
	public required string Path { get; init; }

	/// <summary>Gets the query parameters.</summary>
	/// <value>Each value is fixed text or <c>{argument}</c>.</value>
	public IReadOnlyDictionary<string, string>? Query { get; init; }

	/// <summary>Gets the request headers.</summary>
	/// <value>Each value is fixed text or <c>{argument}</c>.</value>
	public IReadOnlyDictionary<string, string>? Headers { get; init; }

	/// <summary>Gets the JMESPath expression over the arguments that builds the request body.</summary>
	/// <value>An expression, or <see langword="null"/> to send the arguments not used elsewhere.</value>
	public string? Body { get; init; }

	/// <summary>Gets the JSON Schema of the arguments.</summary>
	/// <value>A schema of the supported subset, or <see langword="null"/>.</value>
	public JsonElement? Input { get; init; }

	/// <summary>Gets what is taken from the response.</summary>
	/// <value>The selection and its schema, or <see langword="null"/>.</value>
	public RestOutputDefinition? Output { get; init; }

	/// <summary>Gets how a list is read page by page.</summary>
	/// <value>The paging settings, or <see langword="null"/> for an operation that does not page.</value>
	public RestPagingDefinition? Paging { get; init; }

	/// <summary>Gets what a status means, keyed by a status such as <c>404</c> or a range such as <c>500-599</c>.</summary>
	/// <value>The mappings, or <see langword="null"/>.</value>
	public IReadOnlyDictionary<string, RestErrorMapping>? Errors { get; init; }

	/// <summary>Gets a value indicating whether repeating the call is harmless.</summary>
	/// <value><see langword="true"/> when the operation can be sent again without a second effect.</value>
	public bool Idempotent { get; init; }

	/// <summary>Gets the header that carries the idempotency key.</summary>
	/// <value>A header name, or <see langword="null"/> when the service takes no key.</value>
	public string? IdempotencyHeader { get; init; }
}
