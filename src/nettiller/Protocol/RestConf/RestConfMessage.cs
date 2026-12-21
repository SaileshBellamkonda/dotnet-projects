// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Globalization;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// A request or an answer of an <see cref="IRestConfExchange"/>.
/// </summary>
internal sealed record RestConfMessage
{
	/// <summary>Gets the method of a request.</summary>
	/// <value><see langword="null"/> in an answer.</value>
	public HttpMethod? Method { get; init; }

	/// <summary>Gets the address of a request.</summary>
	/// <value><see langword="null"/> in an answer.</value>
	public Uri? Address { get; init; }

	/// <summary>Gets the status of an answer.</summary>
	/// <value>Zero in a request.</value>
	public int StatusCode { get; init; }

	/// <summary>Gets the headers, whose names are compared without case.</summary>
	/// <value>A request holds <c>Accept</c>, <c>Authorization</c>, <c>Content-Type</c>, <c>If-Match</c> and <c>If-Unmodified-Since</c> at most; an answer holds <c>Accept-Patch</c>, <c>Allow</c>, <c>Content-Type</c>, <c>ETag</c>, <c>Last-Modified</c> and <c>Location</c> at most.</value>
	public IReadOnlyDictionary<string, string> Headers { get; init; } = ReadOnlyDictionary<string, string>.Empty;

	/// <summary>Gets the body.</summary>
	/// <value>Empty when there is none.</value>
	public ReadOnlyMemory<byte> Body { get; init; }

	/// <summary>Gets why the body of an answer that reports an applied change could not be read.</summary>
	/// <value><see langword="null"/> when the body is whole, and for every answer that reports no change.</value>
	public NetTillerException? BodyFailure { get; init; }

	/// <summary>Creates the headers of a message.</summary>
	/// <param name="headers">The names and values.</param>
	/// <returns>The headers.</returns>
	public static IReadOnlyDictionary<string, string> HeadersOf(params (string Name, string Value)[] headers) =>
		headers.ToDictionary(header => header.Name, header => header.Value, StringComparer.OrdinalIgnoreCase);

	/// <summary>Returns the method, the status, the names of the headers and the size of the body, never a value, which can be a secret.</summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture,
		$"RestConfMessage {{ Method = {Method}, StatusCode = {StatusCode}, Headers = {string.Join(", ", Headers.Keys)}, BodyLength = {Body.Length} }}");
}
