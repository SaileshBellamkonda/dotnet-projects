// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The input of the <c>Http/Soap</c> step, which posts one SOAP envelope.</summary>
/// <param name="Connection">The name of an <c>http</c> connection.</param>
/// <param name="Path">The path below the address of the connection, which may hold a query. A full address is refused.</param>
/// <param name="Body">
/// The XML elements that go into the SOAP body. Each declares the namespaces it uses; text outside an element and a document type definition are refused.
/// </param>
/// <param name="Action">The SOAP action, in printable ASCII without <c>"</c> and <c>\</c>, or <see langword="null"/> for none.</param>
/// <param name="Version">The SOAP version.</param>
/// <param name="SoapHeader">The XML elements that go into the SOAP header, read as <paramref name="Body"/> is, or <see langword="null"/> for no header.</param>
/// <param name="Headers">HTTP headers, with the same ones refused as in <see cref="HttpSendRequestV1"/>, and <c>SOAPAction</c>.</param>
/// <remarks>
/// The input is kept in the history of the run, so it must hold no secret, such as the password of a security header.
/// <paramref name="Body"/> and <paramref name="SoapHeader"/> together take up to <see cref="HttpStepOptions.MaxInlineBytes"/>.
/// </remarks>
public sealed record HttpSoapRequestV1(
	[ConnectionName("http")] string Connection,
	string Path,
	string Body,
	string? Action = null,
	HttpSoapVersion Version = HttpSoapVersion.Soap11,
	string? SoapHeader = null,
	IReadOnlyDictionary<string, string>? Headers = null)
{
	/// <summary>Gets the time limit of the request.</summary>
	/// <value>A positive time, or <see langword="null"/> for the limit of the connection.</value>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the key that lets a service recognize a repeated call.</summary>
	/// <value>With a key the connection may repeat the request; set it only for a service that honours it.</value>
	public string? IdempotencyKey { get; init; }

	/// <summary>Gets a value indicating whether a SOAP fault or an answer outside the 2xx range fails the step.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool FailOnError { get; init; } = true;

	/// <summary>Gets the most bytes to download.</summary>
	/// <value>A positive number that lowers the limit of the connection, or <see langword="null"/>.</value>
	public int? MaxResponseBytes { get; init; }
}
