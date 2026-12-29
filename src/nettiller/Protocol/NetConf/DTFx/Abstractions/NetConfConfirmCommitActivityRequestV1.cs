// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents a request to confirm a confirmed commit.
/// </summary>
/// <param name="PersistId">The token that the confirmed commit returned: 16 to 256 ASCII letters, digits, dots, underscores, tildes or hyphens. It confirms one pending commit and ends with it, and the orchestration history holds it.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 8.4. The candidate datastore is locked around the commit.
/// </para>
/// <para>
/// <b>Delivering the activity again.</b> A commit that was confirmed already no longer has the token, so the device refuses it (<c>[NT:ConfigRejected]</c>). With <see cref="ExpectedConfigXml"/> the activity reads the running configuration after that refusal and succeeds with <see cref="NetConfConfirmCommitActivityResultV1.AlreadyConfirmed"/> when the data is there; a commit that was reverted is not there. Without it the refusal stands, and the orchestration reads the configuration to learn whether the change is in effect.
/// </para>
/// </remarks>
/// <seealso cref="NetConfConfirmCommitActivityResultV1"/>
public sealed record NetConfConfirmCommitActivityRequestV1(string PersistId, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the configuration that the confirmed commit applied.
	/// </summary>
	/// <value>The same text as the <c>ConfigXml</c> of the confirmed commit, or <see langword="null"/> (the default).</value>
	public string? ExpectedConfigXml { get; init; }

	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfConfirmCommitActivityRequestV1 {{ ExpectedConfigLength = {ExpectedConfigXml?.Length ?? 0} }}");
}
