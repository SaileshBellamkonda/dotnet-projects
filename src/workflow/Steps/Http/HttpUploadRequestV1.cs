// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The input of the <c>Http/Upload</c> step, which sends the content of a file as the body of a request.</summary>
/// <param name="Connection">The name of an <c>http</c> connection.</param>
/// <param name="Path">The path below the address of the connection, which may hold a query. A full address is refused.</param>
/// <param name="LocalPath">The absolute path of the file to send from the worker, below one of <see cref="HttpStepOptions.AllowedRoots"/>.</param>
/// <param name="Method">The HTTP method.</param>
/// <param name="Query">Query parameters, appended with their names and values escaped.</param>
/// <param name="Headers">Request headers, with the same ones refused as in <see cref="HttpSendRequestV1"/>.</param>
/// <param name="ContentType">The content type of the file, or <see langword="null"/> for <c>application/octet-stream</c>.</param>
/// <remarks>
/// The file is read as it is sent. A connection with authentication keeps the body in memory and refuses one of more than 4 MiB.
/// </remarks>
public sealed record HttpUploadRequestV1(
	[ConnectionName("http")] string Connection,
	string Path,
	string LocalPath,
	string Method = "PUT",
	IReadOnlyDictionary<string, string>? Query = null,
	IReadOnlyDictionary<string, string>? Headers = null,
	string? ContentType = null)
{
	/// <summary>Gets the time limit of the request.</summary>
	/// <value>A positive time, or <see langword="null"/> for the limit of the connection.</value>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the key that lets a service recognize a repeated write.</summary>
	/// <value>With a key the connection may repeat the request; set it only for a service that honours it.</value>
	public string? IdempotencyKey { get; init; }

	/// <summary>Gets a value indicating whether an answer outside the 2xx range fails the step.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool FailOnError { get; init; } = true;
}
