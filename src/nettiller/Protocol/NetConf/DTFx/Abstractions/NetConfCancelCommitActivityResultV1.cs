// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents the outcome of <see cref="NetConfCancelCommitActivityRequestV1"/>.
/// </summary>
/// <param name="Executed">Whether the cancel reached the device.</param>
/// <seealso cref="NetConfCancelCommitActivityRequestV1"/>
public sealed record NetConfCancelCommitActivityResultV1(bool Executed) : BaseResult
{
	/// <summary>
	/// Gets the warnings of the device.
	/// </summary>
	/// <value>Empty by default.</value>
	public IReadOnlyList<NetConfActivityWarningV1> Warnings { get; init; } = [];

	/// <summary>
	/// Returns a string that describes the result and holds no device text.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfCancelCommitActivityResultV1 {{ Executed = {Executed}, Warnings = {Warnings?.Count ?? 0} }}");
}
