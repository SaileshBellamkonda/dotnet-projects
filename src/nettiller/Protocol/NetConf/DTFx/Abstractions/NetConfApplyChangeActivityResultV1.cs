// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents the outcome of <see cref="NetConfApplyChangeActivityRequestV1"/>.
/// </summary>
/// <param name="Committed"><see langword="true"/> when the change is in effect.</param>
/// <param name="Executed"><see langword="true"/> when the device carried the request out; <see langword="false"/> for a dry run or a request that changed nothing.</param>
/// <remarks>
/// <para>
/// A change that the device refused is a failure of the activity, not a result.
/// </para>
/// </remarks>
public sealed record NetConfApplyChangeActivityResultV1(bool Committed, bool Executed) : BaseResult
{
	/// <summary>
	/// Gets what a dry run would send.
	/// </summary>
	/// <value>The planned operations, with the secrets masked, or <see langword="null"/> when the request was carried out.</value>
	public string? PlannedText { get; init; }

	/// <summary>
	/// Gets the warnings of the change.
	/// </summary>
	/// <value>The warnings, empty when there are none.</value>
	public IReadOnlyList<NetConfActivityWarningV1> Warnings { get; init; } = [];

	/// <summary>
	/// Gets whether the running configuration already held what the request creates, so that nothing was sent.
	/// </summary>
	/// <value><see langword="true"/> for a repeat of a create.</value>
	public bool AlreadyApplied { get; init; }

	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfApplyChangeActivityResultV1 {{ Committed = {Committed}, Executed = {Executed}, Warnings = {Warnings?.Count ?? 0}, PlannedTextLength = {PlannedText?.Length ?? 0} }}");
}
