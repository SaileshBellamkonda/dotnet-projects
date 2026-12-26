// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The input of the <c>Http/Send</c> step.</summary>
/// <param name="Connection">The name of an <c>http</c> connection.</param>
/// <param name="Method">The HTTP method, such as <c>GET</c> or <c>POST</c>.</param>
/// <param name="Path">The path below the address of the connection, which may hold a query. A full address is refused.</param>
/// <param name="Query">Query parameters, appended with their names and values escaped.</param>
/// <param name="Headers">
/// Request headers. Refused, with <c>_</c> read as <c>-</c>: <c>Authorization</c>, <c>Proxy-Authorization</c>, <c>Authentication</c>, <c>Cookie</c>,
/// <c>Cookie2</c>, <c>X-Api-Key</c>, <c>Api-Key</c>, <c>ApiKey</c>, <c>X-Api-Token</c>, <c>X-Auth-Token</c>, <c>X-Access-Token</c>,
/// <c>Private-Token</c>, <c>X-Gitlab-Token</c>, <c>X-Vault-Token</c>, <c>X-Amz-Security-Token</c>, <c>X-Goog-Api-Key</c>,
/// <c>Ocp-Apim-Subscription-Key</c>, <c>Host</c>, <c>Transfer-Encoding</c>, <c>Connection</c>, <c>Proxy-Connection</c>, <c>Keep-Alive</c>,
/// <c>Upgrade</c>, <c>TE</c>, <c>Trailer</c>, <c>Expect</c> and every <c>Content-</c> header. A credential under another name is not recognized;
/// put credentials into the connection. The content type comes from <see cref="HttpBodyV1.ContentType"/>.
/// </param>
/// <param name="Body">The body, or <see langword="null"/> for none.</param>
public sealed record HttpSendRequestV1(
	[ConnectionName("http")] string Connection,
	string Method,
	string Path,
	IReadOnlyDictionary<string, string>? Query = null,
	IReadOnlyDictionary<string, string>? Headers = null,
	HttpBodyV1? Body = null)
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

	/// <summary>Gets the most bytes to download.</summary>
	/// <value>A positive number that lowers the limit of the connection, or <see langword="null"/>.</value>
	public int? MaxResponseBytes { get; init; }
}
