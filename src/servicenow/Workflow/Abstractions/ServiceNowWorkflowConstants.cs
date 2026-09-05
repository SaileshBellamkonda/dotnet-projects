// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Defines the names and versions of the ITSM ticket-dedup workflow and steps, the limits that apply to their inputs,
/// the error codes of their results, and the keys of the data a comparison rule sees.
/// </summary>
/// <remarks>
/// <para>
/// Use the name and version constants to start the workflow from a client without referencing the implementation project, for
/// example <c>client.StartWorkflowAsync(instanceId, WORKFLOW_TICKET_DEDUP_NAME, WORKFLOW_TICKET_DEDUP_VERSION, input)</c>. A behavior change
/// ships as a new version constant alongside the old one, never by editing a released version, because instances started on the old
/// version may still be in flight.
/// </para>
/// <para>
/// The constant names follow the repository's <c>UPPER_SNAKE</c> convention (see <see cref="WorkflowConstants"/>). The runtime strings keep the
/// product-independent <c>ITSM/Ticket/...</c> names, because the workflow and its steps are not tied to ServiceNow.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required for workflow and step naming consistency across distributed workflows.")]
public static class ServiceNowWorkflowConstants
{
	#region Workflow and step names
	/// <summary>The name of the workflow that finds, and by default resolves, duplicate tickets (<see cref="TicketDedupInputV1"/>).</summary>
	public const string WORKFLOW_TICKET_DEDUP_NAME = "ITSM/Ticket/Dedup";

	/// <summary>The version of <see cref="WORKFLOW_TICKET_DEDUP_NAME"/>.</summary>
	public const string WORKFLOW_TICKET_DEDUP_VERSION = "V1";

	/// <summary>The name of the step that finds duplicate tickets (<see cref="ITicketDedupSteps.FindDuplicatesV1Async"/>).</summary>
	public const string STEP_TICKET_FIND_DUPLICATES_NAME = "ITSM/Ticket/FindDuplicates";

	/// <summary>The version of <see cref="STEP_TICKET_FIND_DUPLICATES_NAME"/>.</summary>
	public const string STEP_TICKET_FIND_DUPLICATES_VERSION = "V1";

	/// <summary>The name of the step that resolves duplicate tickets (<see cref="ITicketDedupSteps.ResolveDuplicatesV1Async"/>).</summary>
	public const string STEP_TICKET_RESOLVE_DUPLICATES_NAME = "ITSM/Ticket/ResolveDuplicates";

	/// <summary>The version of <see cref="STEP_TICKET_RESOLVE_DUPLICATES_NAME"/>.</summary>
	public const string STEP_TICKET_RESOLVE_DUPLICATES_VERSION = "V1";
	#endregion

	#region Limits
	/// <summary>The largest number of assignment groups one run accepts. A longer list fails the workflow before anything is scheduled.</summary>
	public const int MAX_ASSIGNMENT_GROUPS = 20;

	/// <summary>The number of tickets read from each assignment group when <see cref="TicketDedupInputV1.MaxTicketsPerGroup"/> is not set.</summary>
	public const int DEFAULT_MAX_TICKETS_PER_GROUP = 500;

	/// <summary>The largest value <see cref="TicketDedupInputV1.MaxTicketsPerGroup"/> may have.</summary>
	public const int MAX_TICKETS_PER_GROUP = 5000;

	/// <summary>
	/// The largest number of tickets one run reads across all of its groups. An input whose groups times
	/// <see cref="TicketDedupInputV1.MaxTicketsPerGroup"/> exceed it is rejected.
	/// </summary>
	public const int MAX_TOTAL_TICKETS = 10000;

	/// <summary>
	/// The largest number of comparison-rule evaluations one run may make. A step stops only cooperatively, when its cancellation token fires (the step timeout, a lost lease or a worker shutdown), so this bound is what keeps a
	/// large input from holding a worker until then. An input whose worst case exceeds it is rejected unless
	/// <see cref="TicketDedupInputV1.ExactMatchFields"/> narrows the comparisons.
	/// </summary>
	public const int MAX_COMPARISONS = 2_000_000;

	/// <summary>
	/// The largest number of rule evaluations when the comparison rule contains a regular-expression or text operator. Those scan whole
	/// descriptions on every pair, so the ceiling is ten times lower than <see cref="MAX_COMPARISONS"/>.
	/// </summary>
	public const int MAX_COMPARISONS_TEXT_RULES = 200_000;

	/// <summary>The largest number of <see cref="TicketDedupInputV1.DerivedFields"/> an input may name.</summary>
	public const int MAX_DERIVED_FIELDS = 8;

	/// <summary>The largest number of <see cref="TicketDerivedFieldV1.Steps"/> a derived field may have.</summary>
	public const int MAX_STEPS_PER_DERIVED_FIELD = 8;

	/// <summary>The number of duplicate tickets one resolve step call handles when <see cref="TicketDedupInputV1.ResolveBatchSize"/> is not set.</summary>
	public const int DEFAULT_RESOLVE_BATCH_SIZE = 50;

	/// <summary>The largest value <see cref="TicketDedupInputV1.ResolveBatchSize"/> may have.</summary>
	public const int MAX_RESOLVE_BATCH_SIZE = 200;

	/// <summary>The most entries any one of the field lists of an input (requested, comparison, exact-match) may have.</summary>
	public const int MAX_FIELDS = 64;

	/// <summary>The longest <see cref="TicketDedupInputV1.ComparisonRule"/>, in characters, measured on its compact JSON text (no white space between tokens).</summary>
	public const int MAX_RULE_LENGTH = 16_384;

	/// <summary>The most fields a <see cref="TicketResolutionV1"/> may set on a ticket.</summary>
	public const int MAX_RESOLUTION_FIELDS = 32;

	/// <summary>
	/// The longest span, in days, that an input may name as a retry wait. A longer one fails the workflow before anything is
	/// scheduled. It is a sanity bound, not a limit of the timer: it keeps the arithmetic of the workflow far from overflow.
	/// </summary>
	public const int MAX_TIMER_DAYS = 366;

	/// <summary>The longest failure message that a result keeps, in characters.</summary>
	public const int MAX_ERROR_LENGTH = 512;

	/// <summary>The most problems that <see cref="TicketDedupValidation.ValidateInputAll"/> and its siblings report for one input, so that a badly broken input does not produce an unbounded list.</summary>
	public const int MAX_VALIDATION_MESSAGES = 20;
	#endregion

	#region Error codes
	/// <summary>The input failed validation. Only used as the reason of a fault raised before any step runs.</summary>
	public const string ERROR_INVALID_INPUT = "InvalidInput";

	/// <summary>The find step failed (for example the ITSM product could not be reached) after its retries.</summary>
	public const string ERROR_FIND_FAILED = "FindFailed";

	/// <summary>
	/// The find stopped early, because a group held more tickets than <see cref="TicketDedupInputV1.MaxTicketsPerGroup"/> or because the
	/// comparison budget ran out. The result carries what was found, and nothing is resolved from a partial find.
	/// </summary>
	public const string ERROR_FIND_TRUNCATED = "FindTruncated";

	/// <summary>A resolve call or a single ticket's resolution failed.</summary>
	public const string ERROR_RESOLVE_FAILED = "ResolveFailed";
	#endregion

	#region Comparison rule data
	/// <summary>The key, in the data a comparison rule sees, of the ticket that is the candidate primary.</summary>
	public const string RULE_DATA_PRIMARY = "primary";

	/// <summary>The key, in the data a comparison rule sees, of the ticket that is tested as a duplicate.</summary>
	public const string RULE_DATA_CANDIDATE = "candidate";

	/// <summary>The key, in the data a comparison rule sees, of the assignment group of the primary ticket.</summary>
	public const string RULE_DATA_PRIMARY_GROUP = "primaryGroup";

	/// <summary>The key, in the data a comparison rule sees, of the assignment group of the candidate ticket.</summary>
	public const string RULE_DATA_CANDIDATE_GROUP = "candidateGroup";

	/// <summary>The key, inside <see cref="RULE_DATA_PRIMARY"/> and <see cref="RULE_DATA_CANDIDATE"/>, of the object that holds the values of the derived fields.</summary>
	public const string RULE_DATA_DERIVED = "derived";
	#endregion

	#region Resolution placeholders
	/// <summary>The placeholder that a resolution field value replaces with the ticket number of the primary ticket.</summary>
	public const string PLACEHOLDER_PRIMARY_ID = "primary.id";

	/// <summary>The placeholder that a resolution field value replaces with the product's internal identifier of the primary ticket.</summary>
	public const string PLACEHOLDER_PRIMARY_RECORD_ID = "primary.recordId";

	/// <summary>The placeholder that a resolution field value replaces with the assignment group of the primary ticket.</summary>
	public const string PLACEHOLDER_PRIMARY_GROUP = "primary.group";

	/// <summary>The placeholder that a resolution field value replaces with the ticket number of the duplicate ticket.</summary>
	public const string PLACEHOLDER_DUPLICATE_ID = "duplicate.id";

	/// <summary>The placeholder that a resolution field value replaces with the assignment group of the duplicate ticket.</summary>
	public const string PLACEHOLDER_DUPLICATE_GROUP = "duplicate.group";
	#endregion
}
