// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents the input of the <c>NetConf/ApplyWithVerification</c> orchestration.
/// </summary>
/// <param name="ConfigXml">The change, as the configuration of an <c>edit-config</c> of the candidate datastore.</param>
/// <param name="Connection">Optional override of the connection target of every activity. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// The input is kept verbatim in the orchestration history, so never put a secret in <see cref="ConfigXml"/> or <see cref="ExpectedConfigXml"/>.
/// </remarks>
public sealed record NetConfApplyWithVerificationInputV1(string ConfigXml, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the configuration that the running datastore must hold after the change.
	/// </summary>
	/// <value><see langword="null"/> to use <see cref="ConfigXml"/>.</value>
	/// <remarks>Every element needs a namespace, and only the <c>merge</c> and <c>create</c> operations can be proven by reading. A change with <c>delete</c>, <c>remove</c> or <c>replace</c> needs this member.</remarks>
	public string? ExpectedConfigXml { get; init; }

	/// <summary>
	/// Gets the operation for the parts of <see cref="ConfigXml"/> that name none.
	/// </summary>
	/// <value><see cref="NetConfActivityDefaultOperation.Merge"/> by default.</value>
	public NetConfActivityDefaultOperation DefaultOperation { get; init; }

	/// <summary>
	/// Gets whether the candidate is validated before the commit.
	/// </summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Validate { get; init; }

	/// <summary>
	/// Gets how long the device waits for the confirmation before it reverts.
	/// </summary>
	/// <value>120 seconds by default. It must cover the read-back and its retries.</value>
	public int ConfirmTimeoutSeconds { get; init; } = NetConfActivityConstants.DEFAULT_CONFIRM_TIMEOUT_SECONDS;

	/// <summary>
	/// Gets the value with which the caller marks a change that creates data.
	/// </summary>
	/// <value><see langword="null"/> by default.</value>
	public string? IdempotencyKey { get; init; }

	/// <summary>
	/// Gets the key of the credential domain whose activities are called.
	/// </summary>
	/// <value><see langword="null"/> for the default domain.</value>
	public string? ServiceKey { get; init; }

	/// <summary>
	/// Returns a string that describes the input and holds no configuration and no connection override.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfApplyWithVerificationInputV1 {{ ConfigLength = {ConfigXml?.Length ?? 0}, ConfirmTimeoutSeconds = {ConfirmTimeoutSeconds} }}");
}
