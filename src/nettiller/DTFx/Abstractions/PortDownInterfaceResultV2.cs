// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents what the port-down orchestration found and did for one interface.
/// </summary>
/// <param name="Interface">The interface name, as supplied in <see cref="PortDownInputV2.Interfaces"/>.</param>
/// <param name="InitialState">The interface's state at the first read.</param>
/// <param name="Outcome">What the orchestration did about it.</param>
/// <remarks>
/// <para>
/// One entry per requested interface is carried in <see cref="PortDownResultV2.Interfaces"/>, in the order of <see cref="PortDownInputV2.Interfaces"/>.
/// The members of the primary constructor identify the interface and the headline result; the remaining members hold the evidence and the follow-up the
/// operator needs: the interface's last state, the bounce attempts that ran, the configuration lines remediation would send, and the diagnostic output.
/// </para>
/// <para>
/// Failure text on this record is short and bounded and never contains device output; the diagnostic commands' own results are in <see cref="Diagnostics"/>.
/// </para>
/// </remarks>
public sealed record PortDownInterfaceResultV2(string Interface, PortState InitialState, PortDownOutcome Outcome) : BaseResult
{
	/// <summary>Gets or sets the interface name as the device itself reports it in the status output.</summary>
	/// <value>The name (for example <c>GigabitEthernet0/1</c> for an input of <c>Gi0/1</c>), or <see langword="null"/> when the platform does not report one or the output could not be read.</value>
	public string? DeviceInterface { get; init; }

	/// <summary>Gets or sets the interface's state at the last read the orchestration took.</summary>
	/// <value>A <see cref="PortState"/>. Equal to <see cref="InitialState"/> when the interface was never read again.</value>
	public PortState FinalState { get; init; }

	/// <summary>Gets or sets how many bounce attempts ran for this interface.</summary>
	/// <value>A count from 0 (no bounce ran) to <see cref="PortDownInputV2.MaxBounceAttempts"/>.</value>
	public int BounceAttempts { get; init; }

	/// <summary>Gets or sets whether an operator must review this interface before anything is sent to it again.</summary>
	/// <value>
	/// <see langword="true"/> for <see cref="PortDownOutcome.ErrDisabled"/>, <see cref="PortDownOutcome.LeftShutdown"/>, a <see cref="PortDownOutcome.SkippedAdminDown"/> found
	/// already shut down when a bounce began, and a <see cref="PortDownOutcome.RemediationFailed"/> whose push may have left the device changed;
	/// <see langword="false"/> otherwise.
	/// </value>
	public bool RequiresOperator { get; init; }

	/// <summary>Gets or sets the configuration lines remediation would send.</summary>
	/// <value>The lines, for <see cref="PortDownOutcome.Planned"/> and, in a dry run, for <see cref="PortDownOutcome.SkippedRequiresOptIn"/>; otherwise <see langword="null"/>.</value>
	public IReadOnlyList<string>? PlannedCommands { get; init; }

	/// <summary>Gets or sets the diagnostic commands' results, when <see cref="PortDownActions.Diagnose"/> ran for this interface.</summary>
	/// <value>The results, in the order the commands ran, or an empty list when the diagnostic batch itself failed, or <see langword="null"/> when diagnosis did not run.</value>
	public IReadOnlyList<DeviceCommandResultV2>? Diagnostics { get; init; }

	/// <summary>Gets or sets the <see cref="DeviceErrorCodes"/> value describing why remediation did not finish.</summary>
	/// <value>A code for <see cref="PortDownOutcome.RemediationFailed"/> and <see cref="PortDownOutcome.LeftShutdown"/>, otherwise <see langword="null"/>.</value>
	public string? ErrorCode { get; init; }

	/// <summary>Gets or sets a short, bounded description of the failure. It never contains device output.</summary>
	/// <value>A message, or <see langword="null"/> when there was no failure.</value>
	public string? Error { get; init; }
}
