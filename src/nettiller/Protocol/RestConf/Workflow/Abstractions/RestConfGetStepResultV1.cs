// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow;

/// <summary>
/// Represents the answer of the device to a <see cref="RestConfGetStepRequestV1"/>.
/// </summary>
/// <param name="StatusCode">The HTTP status code of the answer: 200 when the device sent data, 204 when the resource exists and holds none, 404 when it does not exist.</param>
/// <param name="Found"><see langword="true"/> when the resource exists; <see langword="false"/> when the device answered 404. A missing resource is an answer, not a failure.</param>
/// <param name="Body">The data of the answer, scrubbed of the secrets of the credential domain, or <see langword="null"/> when there is none.</param>
/// <param name="Encoding">The encoding of <paramref name="Body"/>, or <see langword="null"/> when there is no body.</param>
/// <param name="ETag">The entity tag of the resource, or <see langword="null"/> when the device sent none.</param>
/// <remarks>
/// <para>
/// A body is whole or the step fails: it is never cut. A body longer than the largest output length of the credential domain (<c>NetTillerStepOptions.MaxOutputLength</c>) fails the step with <c>[NT:OutputLimitExceeded]</c>, so a host
/// that reads large subtrees raises that limit. The body is device data and is kept in the workflow history; the step removes the secrets of the credential domain from it and no others.
/// </para>
/// </remarks>
/// <seealso cref="RestConfGetStepRequestV1"/>
public sealed record RestConfGetStepResultV1(int StatusCode, bool Found, string? Body = null, RestConfStepEncoding? Encoding = null, string? ETag = null) : BaseResult
{
	/// <summary>
	/// Returns the status and the size of the body, never the body, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RestConfGetStepResultV1 {{ StatusCode = {StatusCode}, Found = {Found}, BodyLength = {Body?.Length ?? 0} }}");
}
