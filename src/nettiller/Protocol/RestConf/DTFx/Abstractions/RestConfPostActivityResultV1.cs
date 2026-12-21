// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Represents the answer of the device to a <see cref="RestConfPostActivityRequestV1"/>.
/// </summary>
/// <param name="StatusCode">The HTTP status code of the answer: 201 when the device created the resource, otherwise another success status. Zero for a dry run, which sends nothing.</param>
/// <param name="Executed"><see langword="true"/> when the device carried the request out; <see langword="false"/> for a dry run.</param>
/// <param name="ETag">The entity tag of the resource after the write, or <see langword="null"/> when the device sent none.</param>
/// <param name="PlannedText">What a dry run would send, with the secrets masked, or <see langword="null"/> when the request was not a dry run.</param>
/// <remarks>
/// <para>
/// A write that the device refused is a failure of the activity, not a result. The text of a body or of a plan is device data, kept in the orchestration history, and the activity removes the secrets of the credential domain from it and no others.
/// </para>
/// </remarks>
/// <seealso cref="RestConfPostActivityRequestV1"/>
public sealed record RestConfPostActivityResultV1(int StatusCode, bool Executed, string? ETag = null, string? PlannedText = null) : BaseResult
{
	/// <summary>
	/// Gets the data that the device returned with the answer.
	/// </summary>
	/// <value>The data, scrubbed of the secrets of the credential domain, or <see langword="null"/> when the answer has none. A body that cannot be read as a document of its encoding is left out.</value>
	public string? Body { get; init; }

	/// <summary>
	/// Gets the encoding of <see cref="Body"/>.
	/// </summary>
	/// <value>The encoding, or <see langword="null"/> when there is no body.</value>
	public RestConfActivityEncoding? Encoding { get; init; }

	/// <summary>
	/// Gets the address of the created resource.
	/// </summary>
	/// <value>The <c>Location</c> header of the answer as text, scrubbed of the secrets of the credential domain and never followed; <see langword="null"/> when the device sent none.</value>
	public string? Location { get; init; }

	/// <summary>
	/// Returns the status and the sizes of the texts, never the texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RestConfPostActivityResultV1 {{ StatusCode = {StatusCode}, Executed = {Executed}, BodyLength = {Body?.Length ?? 0}, PlannedTextLength = {PlannedText?.Length ?? 0} }}");
}
