// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of a network device connectivity probe.
/// </summary>
/// <param name="Connected"><see langword="true"/> if the session connected, authenticated, and reached the device prompt.</param>
/// <param name="Host">The host that was probed, after applying any connection override.</param>
/// <param name="Port">The port that was probed, after applying any connection override; zero when the port could not be resolved (the credential domain selected no session protocol, or its protocol has no default port and no port was named).</param>
/// <param name="DeviceType">The device type that was used, or <see langword="null"/> if none was configured.</param>
/// <param name="Prompt">The device prompt, or <see langword="null"/> if the connection did not succeed.</param>
/// <param name="ServerVersion">The SSH server's identification string, or <see langword="null"/> if the connection did not succeed.</param>
/// <param name="HostKeyName">The name of the host key algorithm presented by the device, or <see langword="null"/> if unavailable.</param>
/// <param name="HostKeyFingerprintSha256">The SHA-256 fingerprint of the host key presented by the device, or <see langword="null"/> if unavailable.</param>
/// <param name="ErrorCode">A <see cref="DeviceErrorCodes"/> value describing why the probe failed, or <see langword="null"/> if <see cref="Connected"/> is <see langword="true"/>.</param>
/// <param name="Error">A diagnostic message describing why the probe failed, or <see langword="null"/> if <see cref="Connected"/> is <see langword="true"/>.</param>
/// <param name="Duration">The wall-clock time the probe took.</param>
/// <remarks>
/// A transport-level failure (DNS, refused, authentication, host key mismatch, timeout) is reported through
/// <see cref="Connected"/>, <see cref="ErrorCode"/>, and <see cref="Error"/> instead of raising, so an orchestration can
/// branch on reachability without a retry policy. A worker configuration failure still raises.
/// <see cref="HostKeyFingerprintSha256"/> is public key material and is safe to persist in the DTFx orchestration history.
/// </remarks>
/// <seealso cref="DeviceProbeRequestV2"/>
public sealed record DeviceProbeResultV2(
	bool Connected,
	string Host,
	int Port,
	string? DeviceType = null,
	string? Prompt = null,
	string? ServerVersion = null,
	string? HostKeyName = null,
	string? HostKeyFingerprintSha256 = null,
	string? ErrorCode = null,
	string? Error = null,
	TimeSpan Duration = default
	) : BaseResult
{
	/// <summary>
	/// Gets or sets the category of the failure that <see cref="ErrorCode"/> reports, when it is a device failure of the library.
	/// </summary>
	/// <value>
	/// The category, read from the data of the exception that the library raised (the connection or the login that failed), or <see cref="DeviceFailureKind.ActivityTimeout"/> when the time limit of the activity elapsed.
	/// <see langword="null"/> when there is no failure. It is never derived from the message text.
	/// </value>
	/// <remarks>
	/// A failure raised before the probe (a request the worker refuses, such as a call over Telnet that the Telnet package does not allow) and a failure the worker raises as an <c>[NT:Code]</c> task failure are not
	/// returned by the activity. The wait orchestration (<see cref="NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME"/>) turns such a failure into a result that carries the code, the message and
	/// <see cref="IsRetriable"/> (read from the code, <see cref="NetTillerFailure.IsNonRetriable(Exception?)"/>) and no category: a category is a member of a result that the worker returned.
	/// </remarks>
	public DeviceFailureKind? FailureKind { get; init; }

	/// <summary>
	/// Gets or sets whether repeating the operation can succeed, when <see cref="ErrorCode"/> reports a failure.
	/// </summary>
	/// <value>
	/// <see langword="true"/> for a transient failure (a dropped connection, a busy device, a timeout), <see langword="false"/> for a deterministic or dangerous one (rejected credentials, a rejected line, output over
	/// the limit). For a failure of the library it is the library's own classification; for the others it follows <see cref="NetTillerFailure.IsNonRetriableCode(string?)"/>. <see langword="null"/> when there is no failure.
	/// Retriable does not mean safe to repeat for a change of configuration: check the rollback outcome and the partial flag of the failure first.
	/// </value>
	public bool? IsRetriable { get; init; }
}
