// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// Represents the data that the device returned.
/// </summary>
/// <param name="Data">The <c>data</c> element of the reply as XML, without the secrets of the credential domain, or <see langword="null"/> when there is none. It is device data, kept in the workflow history.</param>
/// <param name="Truncated"><see langword="true"/> when the client cut the reply.</param>
/// <remarks>
/// <para>
/// A reply longer than the largest output that a step returns is a failure (<c>[NT:OutputLimitExceeded]</c>), not a cut document: narrow the filter.
/// </para>
/// </remarks>
/// <seealso cref="NetConfGetConfigStepRequestV1"/>
public sealed record NetConfGetConfigStepResultV1(string? Data = null, bool Truncated = false) : BaseResult
{
	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfGetConfigStepResultV1 {{ DataLength = {Data?.Length ?? 0}, Truncated = {Truncated} }}");
}
