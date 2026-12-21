// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Represents the answer of the device to a <see cref="RestConfDeleteActivityRequestV1"/>.
/// </summary>
/// <param name="StatusCode">The HTTP status code of the answer: 204 when the device deleted the resource (or another success status), 404 when <see cref="AlreadyMissing"/> is set. Zero for a dry run, which sends nothing.</param>
/// <param name="Executed"><see langword="true"/> when the device carried the delete out; <see langword="false"/> for a dry run, and when the resource was already missing.</param>
/// <param name="PlannedText">What a dry run would send, with the secrets masked, or <see langword="null"/> when the request was not a dry run.</param>
/// <remarks>
/// <para>
/// A delete that the device refused is a failure of the activity, not a result, except a refusal that <see cref="RestConfDeleteActivityRequestV1.IgnoreMissing"/> turns into a success. The text of a plan is device data, kept in the orchestration history, and
/// the activity removes the secrets of the credential domain from it and no others.
/// </para>
/// </remarks>
/// <seealso cref="RestConfDeleteActivityRequestV1"/>
public sealed record RestConfDeleteActivityResultV1(int StatusCode, bool Executed, string? PlannedText = null) : BaseResult
{
	/// <summary>
	/// Gets whether the resource did not exist when the activity ran.
	/// </summary>
	/// <value><see langword="true"/> when <see cref="RestConfDeleteActivityRequestV1.IgnoreMissing"/> was set and the device holds no such resource, so nothing was deleted; defaults to <see langword="false"/>.</value>
	public bool AlreadyMissing { get; init; }

	/// <summary>
	/// Returns the status and the size of the plan, never the plan, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RestConfDeleteActivityResultV1 {{ StatusCode = {StatusCode}, Executed = {Executed}, AlreadyMissing = {AlreadyMissing}, PlannedTextLength = {PlannedText?.Length ?? 0} }}");
}
