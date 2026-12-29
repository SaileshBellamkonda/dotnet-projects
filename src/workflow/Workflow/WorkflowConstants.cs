// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Defines constants for workflow and step names and versions.
/// </summary>
/// <remarks>
/// <para>
/// This static class provides centralized workflow names and version identifiers to ensure consistency across
/// all workflows in the solution. Using these constants prevents hardcoding string literals throughout the
/// codebase and reduces the risk of naming inconsistencies that could cause workflow failures.
/// </para>
/// <para>
/// The constants use underscore naming convention to comply with workflow and step naming standards,
/// which is why the CA1707 naming analyzer is suppressed. This naming pattern is required for proper distributed
/// workflow coordination and ensures compatibility with the Workflow runtime.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required for workflow and step naming consistency across distributed workflows.")]
public static class WorkflowConstants
{
	#region Workflow Names
	/// <summary>
	/// Gets the name identifier for the cleanup workflow that manages removal of old workflow instances.
	/// </summary>
	/// <value>
	/// The constant string value "CleanupWorkflow".
	/// </value>
	/// <remarks>
	/// This name is used when scheduling or querying cleanup workflows. It identifies the workflow type
	/// across all versions and should be combined with a version constant when registering or invoking specific versions.
	/// </remarks>
	public const string WORKFLOW_CLEANUP_NAME = "CleanupWorkflow";

	/// <summary>
	/// Gets the version identifier for version 2 of the cleanup workflow with enhanced features and performance improvements.
	/// </summary>
	/// <value>
	/// The constant string value "V2".
	/// </value>
	/// <remarks>
	/// Version 2 includes improvements over the initial cleanup workflow implementation such as better error handling,
	/// enhanced logging, and optimized batch processing for large-scale instance cleanup operations.
	/// </remarks>
	public const string WORKFLOW_CLEANUP_VERSION_2 = "V2";
	#endregion

	#region Entity Call Workflow Constants

	/// <summary>
	/// Gets the name of the built-in workflow that makes one entity call for a caller outside any workflow.
	/// </summary>
	/// <value>
	/// The constant string value "Workflow/EntityCall".
	/// </value>
	/// <remarks>
	/// Registered by <c>AddEntityCallWorkflow</c>. Reserved: the REST API starts it only through its entity call route,
	/// which has a permission of its own, so do not register anything else under this name.
	/// </remarks>
	public const string WORKFLOW_ENTITY_CALL_NAME = "Workflow/EntityCall";

	/// <summary>Gets the version of the built-in entity call workflow.</summary>
	/// <value>The constant string value "V1".</value>
	public const string WORKFLOW_ENTITY_CALL_VERSION = "V1";

	#endregion

	#region Event Relay Workflow Constants

	/// <summary>
	/// Gets the name of the built-in workflow that sends one event to a workflow instance.
	/// </summary>
	/// <value>
	/// The constant string value "Workflow/EventRelay".
	/// </value>
	/// <remarks>
	/// Registered by <c>AddEventRelayWorkflow</c>. Reserved: its input chooses the instance that receives the event, so it
	/// is for trusted host code only, and nothing else may be registered under this name.
	/// </remarks>
	public const string WORKFLOW_EVENT_RELAY_NAME = "Workflow/EventRelay";

	/// <summary>Gets the version of the built-in event relay workflow.</summary>
	/// <value>The constant string value "V1".</value>
	public const string WORKFLOW_EVENT_RELAY_VERSION = "V1";

	#endregion
}
