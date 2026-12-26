// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines the contract for asynchronous steps that initiate and track phone call notifications within the OpsRotaPlus system, supporting escalation, compliance, and audit requirements.
/// </summary>
/// <remarks>
/// <para>
/// <b>Overview:</b> This interface specifies the set of steps required for orchestrating phone call notifications as part of incident response, on-call escalation, and compliance workflows in OpsRotaPlus. It abstracts telephony provider integration, ensures consistent status tracking, and supports auditability and automation.
/// </para>
/// <para>
/// <b>Key Capabilities:</b>
/// <list type="bullet">
///   <item>Initiates outbound phone calls to users with customizable messages and returns a unique call identifier for tracking.</item>
///   <item>Retrieves the real-time status of phone calls, supporting workflow branching and escalation logic.</item>
///   <item>Enables integration with multiple telephony providers while decoupling business logic from provider-specific details.</item>
///   <item>Ensures all steps are idempotent, auditable, and compliant with telephony regulations.</item>
/// </list>
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
///   <item>Escalation workflows requiring urgent voice notifications to on-call personnel or stakeholders.</item>
///   <item>Automated incident response where phone calls supplement or replace SMS/email alerts for critical events.</item>
///   <item>Compliance-driven communication requiring detailed audit trails of notification attempts, outcomes, and user acknowledgments.</item>
///   <item>Integration with the workflow engine for coordinating multi-step notification and escalation processes.</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration Notes:</b>
/// <list type="bullet">
///   <item>Implementations must securely handle user identifiers and message content, ensuring data privacy and regulatory compliance.</item>
///   <item>All steps should be idempotent and support retry semantics as required by workflow patterns.</item>
///   <item>Call status values must align with <see cref="PhoneCallStatus"/> and telephony industry standards for interoperability.</item>
///   <item>Audit logging of all step invocations, parameters, and outcomes is required for compliance and troubleshooting.</item>
/// </list>
/// </para>
/// <para>
/// <b>Extensibility:</b> This interface may be extended to support additional notification channels, advanced call routing, or multi-factor escalation as requirements evolve.
/// </para>
/// </remarks>
public interface IOpsRotaPlusPhoneCallNotificationSteps
{
	/// <summary>
	/// Calls the phone number stored for a user (<c>User.Phone</c>), reads out a message and returns the call id.
	/// </summary>
	/// <param name="userId">The user to call.</param>
	/// <param name="message">The message to read out.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the provider's call id, or <see langword="null"/>, which means the call
	/// was not made.
	/// </returns>
	/// <remarks>
	/// <para>
	/// An unknown or inactive user, or a user without a phone number, answers <see langword="null"/> and no call is made.
	/// </para>
	/// <para>
	/// <see cref="GetPhoneCallStatusAsync"/> takes the returned id to look up the status of the call.
	/// </para>
	/// <para>
	/// The text is recorded in workflow history. E-mail addresses and phone numbers are masked only when the value is
	/// passed as <see cref="MaskedText"/>, which a <see langword="string"/> converts to; a step called by name with plain
	/// JSON records it as given. It must therefore hold no contact detail or URL.
	/// </para>
	/// </remarks>
	[Step(Name = "OpsRotaPlus/MakePhoneCall", Version = "V1", Label = "Make a phone call",
		Description = "Calls the phone number of a user and reads out a message.", ConnectionsMarked = true)]
	Task<string?> MakePhoneCallAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves the current status of a previously initiated phone call using its unique call identifier, enabling real-time tracking and workflow branching.
	/// </summary>
	/// <param name="callId">A <see cref="string"/> representing the unique identifier of the phone call to query. This value is returned by <see cref="MakePhoneCallAsync"/> and must not be <see langword="null"/> or empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="PhoneCallStatus"/> enumeration value representing the current state of the call.</returns>
	/// <remarks>
	/// <para>
	/// <b>Behavior:</b> This method enables workflows, monitoring systems, and dashboards to track the lifecycle and outcome of phone calls initiated via <see cref="MakePhoneCallAsync"/>. Status values are defined by <see cref="PhoneCallStatus"/> and correspond to telephony industry standards. Consumers should poll this method periodically to update notification dashboards or trigger escalation steps.
	/// </para>
	/// <para>
	/// <b>Status Values:</b>
	/// <list type="bullet">
	///   <item><see cref="PhoneCallStatus.Queued"/>: The call is queued and waiting to be initiated.</item>
	///   <item><see cref="PhoneCallStatus.Ringing"/>: The call is ringing the recipient's phone.</item>
	///   <item><see cref="PhoneCallStatus.InProgress"/>: The call is currently connected and in progress.</item>
	///   <item><see cref="PhoneCallStatus.Completed"/>: The call was completed successfully and the message was delivered.</item>
	///   <item><see cref="PhoneCallStatus.Busy"/>: The recipient's line is busy and the call could not be completed.</item>
	///   <item><see cref="PhoneCallStatus.Failed"/>: The call failed to connect due to a technical or provider error.</item>
	///   <item><see cref="PhoneCallStatus.NoAnswer"/>: The call was not answered by the recipient within the allowed time.</item>
	///   <item><see cref="PhoneCallStatus.Cancelled"/>: The call was cancelled before being answered or completed.</item>
	///   <item><see cref="PhoneCallStatus.Unknown"/>: The status of the call could not be determined.</item>
	/// </list>
	/// </para>
	/// <para>
	/// <b>Implementation Notes:</b>
	/// <list type="bullet">
	///   <item>Implementations must ensure accurate, real-time status reporting and handle all possible call states, including provider-specific error codes.</item>
	///   <item>All status transitions should be logged for audit and compliance purposes.</item>
	///   <item>Consumers should handle unknown or new status values gracefully for forward compatibility.</item>
	/// </list>
	/// </para>
	/// <para>
	/// <b>Example Usage:</b>
	/// <code>
	/// var status = await steps.GetPhoneCallStatusAsync(callId);
	/// if (status == GoldBull.OpsRotaPlus.PhoneCallStatus.Completed) {
	///     // Proceed with next workflow step
	/// }
	/// </code>
	/// </para>
	/// </remarks>
	/// <seealso cref="PhoneCallStatus"/>
	[Step(Name = "OpsRotaPlus/GetPhoneCallStatus", Version = "V1", Label = "Get the status of a phone call",
		Description = "Asks the telephony provider for the status of a call.", ConnectionsMarked = true)]
	Task<PhoneCallStatus> GetPhoneCallStatusAsync(string callId, CancellationToken cancellationToken = default);
}
