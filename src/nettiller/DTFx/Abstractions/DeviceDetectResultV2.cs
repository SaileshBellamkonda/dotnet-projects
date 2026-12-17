// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>Represents the result of detecting a network device's device type.</summary>
/// <param name="Connected"><see langword="true"/> if the session connected and ran the detection probes.</param>
/// <param name="Host">The host that was probed, after applying any connection override.</param>
/// <param name="Port">The port that was probed, after applying any connection override; zero when the port could not be resolved (the credential domain selected no session protocol, or its protocol has no default port and no port was named).</param>
/// <param name="BestMatch">The most likely device type, or <see langword="null"/> if nothing matched or the connection did not succeed.</param>
/// <param name="BestAccuracy">The confidence of <see cref="BestMatch"/> (1-99), or 0 if <see cref="BestMatch"/> is <see langword="null"/>.</param>
/// <param name="Candidates">Every device type that matched, most confident first; ties keep the order the candidates were tried in. <see langword="null"/> if the connection did not succeed.</param>
/// <param name="ErrorCode">A <see cref="DeviceErrorCodes"/> value describing why detection failed, or <see langword="null"/> if <see cref="Connected"/> is <see langword="true"/>.</param>
/// <param name="Error">A diagnostic message describing why detection failed, or <see langword="null"/> if <see cref="Connected"/> is <see langword="true"/>.</param>
/// <param name="Duration">The wall-clock time detection took.</param>
/// <remarks>
/// <para>
/// A transport-level failure (DNS, refused, authentication, host key mismatch, timeout) is reported through
/// <see cref="Connected"/>, <see cref="ErrorCode"/>, and <see cref="Error"/> instead of raising, so an orchestration can branch
/// on reachability without a retry policy. A worker configuration failure still raises.
/// </para>
/// <para>
/// <see cref="BestMatch"/> and every candidate name a platform in the driver registry of the worker, so each can be used as the device type of a target.
/// No command output travels in this result or in the orchestration history; only device-type names and accuracy scores do.
/// </para>
/// </remarks>
/// <seealso cref="DeviceDetectRequestV2"/>
public sealed record DeviceDetectResultV2(
	bool Connected,
	string Host,
	int Port,
	string? BestMatch = null,
	int BestAccuracy = 0,
	IReadOnlyList<DeviceTypeCandidateV2>? Candidates = null,
	string? ErrorCode = null,
	string? Error = null,
	TimeSpan Duration = default
	) : BaseResult
{
	/// <summary>
	/// Gets or sets the category of the failure that <see cref="ErrorCode"/> reports, when it is a device failure of the library.
	/// </summary>
	/// <value>
	/// The category, read from the data of the exception that the library raised (the connection or the probe that failed), or <see cref="DeviceFailureKind.ActivityTimeout"/> when the time limit of the activity elapsed.
	/// <see langword="null"/> when there is no failure. It is never derived from the message text.
	/// </value>
	/// <remarks>
	/// A failure raised before the probe (a request the worker refuses, such as a call over Telnet that the Telnet package does not allow) and a failure the worker raises as an <c>[NT:Code]</c> task failure instead of
	/// returning it carry the code and the retry class (<see cref="NetTillerFailure.IsNonRetriable(Exception?)"/>) in their reason and no category: a category is a member of a result that the worker returned.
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
