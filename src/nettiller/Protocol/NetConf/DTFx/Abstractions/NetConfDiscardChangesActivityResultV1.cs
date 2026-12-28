// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents the outcome of <see cref="NetConfDiscardChangesActivityRequestV1"/>.
/// </summary>
/// <param name="Executed"><see langword="true"/> when the device carried the request out.</param>
public sealed record NetConfDiscardChangesActivityResultV1(bool Executed) : BaseResult
{
	/// <summary>
	/// Gets the warnings of the change.
	/// </summary>
	/// <value>The warnings, empty when there are none.</value>
	public IReadOnlyList<NetConfActivityWarningV1> Warnings { get; init; } = [];

	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfDiscardChangesActivityResultV1 {{ Executed = {Executed}, Warnings = {Warnings?.Count ?? 0} }}");
}
