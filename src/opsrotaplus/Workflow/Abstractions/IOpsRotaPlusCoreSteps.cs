// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Defines the contract for core asynchronous steps in the OpsRotaPlus automation and escalation system, supporting rule evaluation, resource assignment, and escalation matrix resolution for incident and ticket workflows.
/// </summary>
/// <remarks>
/// <para>
/// This interface specifies the durable steps required for automation and escalation in the OpsRotaPlus domain, enabling:
/// <list type="bullet">
///   <item>Evaluation of automation rules against dynamic ticket data to drive automated actions and assignments.</item>
///   <item>Determination of the next available resource in an assignment group, with support for exclusion logic and time window constraints.</item>
///   <item>Resolution of the applicable escalation matrix entry for a given assignment group and ticket context, supporting multi-level escalation flows.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Automated triage and assignment of incidents based on custom rules and resource schedules.</item>
///   <item>Dynamic escalation handling for on-call rotations, including support for complex escalation policies and multi-level escalation.</item>
///   <item>Integration with external ticketing and alerting systems via durable workflows and JSON-based workflows.</item>
/// </list>
/// </para>
/// <para>
/// Implementation notes:
/// <list type="bullet">
///   <item>All methods are asynchronous and designed for use with workflows.</item>
///   <item>Inputs and outputs are compatible with JSON serialization and contract enforcement.</item>
///   <item>Implementations must ensure idempotency, robust error handling, and efficient data access patterns.</item>
///   <item>Every asynchronous method takes a <see cref="CancellationToken"/> as its last parameter; implementations must observe it and stop as soon as it is cancelled.</item>
/// </list>
/// </para>
/// <para>
/// Security considerations:
/// <list type="bullet">
///   <item>All identifiers (rules, resources, groups, escalation matrices) are UUIDs to prevent enumeration attacks.</item>
///   <item>Input validation and contract enforcement are required for all DTOs and parameters.</item>
///   <item>Audit logging is recommended for all step invocations and outcomes.</item>
/// </list>
/// </para>
/// <para>
/// <b>Extensibility:</b>
/// <list type="bullet">
///   <item>Additional steps may be defined for notification, integration, or reporting as needed.</item>
///   <item>Interface is versioned and should be extended with care to maintain backward compatibility.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // steps is the IOpsRotaPlusCoreSteps implementation the host that runs the step provides.
/// Guid? ruleId = await steps.GetApplicableAutomationRuleAsync(ticketData, cancellationToken: cancellationToken);
/// if (ruleId != null) { /* process rule */ }
/// </code>
/// </example>
public interface IOpsRotaPlusCoreSteps
{
	/// <summary>
	/// Asynchronously retrieves the first or next applicable active OpsRotaPlus automation rule for a given ticket.
	/// </summary>
	/// <param name="ticketData">The ticket the rules are judged against. It is recorded in workflow history, so it must hold no contact detail or URL; see the remarks.</param>
	/// <param name="lastProcessedRuleOrder">An optional <see cref="int"/> indicating the last processed rule order. If provided, the search for applicable rules will begin from the next rule order after this value, so rules that share the order of the last answer are skipped.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the applicable active automation rule identifier as a <see cref="Guid"/>, or <see langword="null"/> if no matching rule is found.</returns>
	/// <remarks>
	/// <para>
	/// This method evaluates all active automation rules against the provided ticket data, checking each rule's conditions for applicability.
	/// If <paramref name="lastProcessedRuleOrder"/> is specified, the evaluation starts from the next rule order after the given value.
	/// The method returns the identifier of the first rule that matches all conditions, or <see langword="null"/> if none are found.
	/// A rule with a null or empty condition matches. A rule whose condition cannot be evaluated, such as an object with two or more
	/// operators, does not match.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Supports dynamic rule sets and complex ticket data structures.</item>
	///   <item>Designed for use in workflows and automation workflows.</item>
	///   <item>Ensures idempotency and robust error handling for repeated invocations.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Security and validation:
	/// <list type="bullet">
	///   <item>All rule and ticket identifiers are UUIDs.</item>
	///   <item>Input validation is enforced for all parameters.</item>
	/// </list>
	/// </para>
	/// <para>
	/// The step looks up the active automation rules in the store. E-mail addresses and phone numbers in <paramref name="ticketData"/> are
	/// masked only when it is passed as <see cref="MaskedJson"/>, which a <see cref="System.Text.Json.Nodes.JsonNode"/> converts to, so a
	/// condition that compares an address does not match. A step called by name with plain JSON records it as given.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var ruleId = await steps.GetApplicableAutomationRuleAsync(ticketData, lastProcessedRuleOrder: 2);
	/// if (ruleId != null) { /* process rule */ }
	/// </code>
	/// </example>
	[Step(Name = "OpsRotaPlus/GetApplicableAutomationRule", Version = "V1", Label = "Find an automation rule",
		Description = "Finds the automation rule that applies to a ticket.", ConnectionsMarked = true)]
	Task<Guid?> GetApplicableAutomationRuleAsync(MaskedJson ticketData, int? lastProcessedRuleOrder = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Asynchronously determines the next available resource in a specified assignment group and time window, excluding specified resources.
	/// </summary>
	/// <param name="assignmentGroupId">A <see cref="Guid"/> representing the unique identifier of the assignment group to search within. Must correspond to a valid group in the OpsRotaPlus system.</param>
	/// <param name="startTime">A <see cref="DateTimeOffset"/> indicating the start of the required availability window (inclusive).</param>
	/// <param name="endTime">A <see cref="DateTimeOffset"/> indicating the end of the required availability window. It is not used; see the remarks.</param>
	/// <param name="excludeResourceIds">An optional <see cref="IEnumerable{Guid}"/> containing resource identifiers to exclude from the search. May be <see langword="null"/> or empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the identifier of the next available resource as a <see cref="Guid"/>, or <see langword="null"/> if no suitable resource is found.</returns>
	/// <remarks>
	/// <para>
	/// This method searches for the next available resource in the specified assignment group who is on shift at <paramref name="startTime"/>. <paramref name="endTime"/> is not used, so the person is not promised to be on shift until then.
	/// Resources listed in <paramref name="excludeResourceIds"/> are omitted from consideration. If no available resource is found, the method returns <see langword="null"/>.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Supports exclusion logic for resources already assigned or unavailable.</item>
	///   <item>Takes the people on shift in turn, so a repeated call can answer another person.</item>
	///   <item>Designed for use in automated assignment and escalation workflows.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Security and validation:
	/// <list type="bullet">
	///   <item>All resource and group identifiers are UUIDs.</item>
	///   <item>Input validation is enforced for all parameters.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var resourceId = await steps.GetNextAvailableResourceAsync(groupId, start, end, excludeList);
	/// if (resourceId != null) { /* assign resource */ }
	/// </code>
	/// </example>
	[Step(Name = "OpsRotaPlus/GetNextAvailableResource", Version = "V1", Label = "Find the next available person",
		Description = "Finds who in an assignment group is available for a time window.", ConnectionsMarked = true)]
	Task<Guid?> GetNextAvailableResourceAsync(Guid assignmentGroupId, DateTimeOffset startTime, DateTimeOffset endTime, IEnumerable<Guid>? excludeResourceIds = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Asynchronously resolves the applicable active OpsRotaPlus escalation matrix identifier for a given assignment group and ticket context.
	/// </summary>
	/// <param name="assignmentGroupId">A <see cref="Guid"/> representing the unique identifier of the assignment group. Must correspond to a valid group in the OpsRotaPlus system.</param>
	/// <param name="ticketData">The ticket the matrix entries are judged against. It is recorded in workflow history, so it must hold no contact detail or URL; see the remarks.</param>
	/// <param name="lastProcessedLevel">An optional <see cref="int"/> indicating the last processed escalation level. If provided, the search for applicable escalation matrix entries will begin from the next level after this value.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the identifier of the applicable active escalation matrix entry as a <see cref="Guid"/>, or <see langword="null"/> if no matching entry is found.</returns>
	/// <remarks>
	/// <para>
	/// This method evaluates all active escalation matrix entries for the specified assignment group against the provided ticket data, checking each entry's conditions for applicability.
	/// If <paramref name="lastProcessedLevel"/> is specified, the evaluation starts from the next escalation level after the given value. The method returns the identifier of the first entry that matches all conditions, or <see langword="null"/> if none are found.
	/// An entry with a null or empty condition matches. An entry whose condition cannot be evaluated, such as an object with two or
	/// more operators, also matches, so that somebody is still notified.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Supports multi-level escalation flows and complex escalation policies.</item>
	///   <item>Handles dynamic ticket data and assignment group configurations.</item>
	///   <item>Designed for use in workflows and incident management workflows.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Security and validation:
	/// <list type="bullet">
	///   <item>All escalation matrix and group identifiers are UUIDs.</item>
	///   <item>Input validation is enforced for all parameters.</item>
	/// </list>
	/// </para>
	/// <para>
	/// The step looks up the active escalation matrix entries of the group in the store. E-mail addresses and phone numbers in <paramref name="ticketData"/> are
	/// masked only when it is passed as <see cref="MaskedJson"/>, which a <see cref="System.Text.Json.Nodes.JsonNode"/> converts to, so a
	/// condition that compares an address does not match. A step called by name with plain JSON records it as given.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// var escalationId = await steps.GetApplicableEscalationMatrixIdAsync(groupId, ticketData, lastProcessedLevel: 1);
	/// if (escalationId != null) { /* escalate incident */ }
	/// </code>
	/// </example>
	[Step(Name = "OpsRotaPlus/GetApplicableEscalationMatrixId", Version = "V1", Label = "Find an escalation level",
		Description = "Finds the escalation level of a group that applies to a ticket.", ConnectionsMarked = true)]
	Task<Guid?> GetApplicableEscalationMatrixIdAsync(Guid assignmentGroupId, MaskedJson ticketData, int? lastProcessedLevel = null, CancellationToken cancellationToken = default);
}
