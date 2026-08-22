// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Defines constants for Durable Task Framework orchestration and activity names and versions.
/// </summary>
/// <remarks>
/// <para>
/// This static class provides centralized orchestration names and version identifiers to ensure consistency across
/// all DTFx workflows in the solution. Using these constants prevents hardcoding string literals throughout the
/// codebase and reduces the risk of naming inconsistencies that could cause orchestration failures.
/// </para>
/// <para>
/// The constants use underscore naming convention to comply with DTFx orchestration and activity naming standards,
/// which is why the CA1707 naming analyzer is suppressed. This naming pattern is required for proper distributed
/// workflow coordination and ensures compatibility with the DTFx runtime.
/// </para>
/// </remarks>
/// <seealso href="https://github.com/Azure/durabletask">Durable Task Framework Documentation</seealso>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required for DTFx orchestration and activity naming consistency across distributed workflows.")]
public static class DTFxCoreConstants
{
	#region Orchestration Names
	/// <summary>
	/// Gets the name identifier for the cleanup orchestration that manages removal of old orchestration instances.
	/// </summary>
	/// <value>
	/// The constant string value "CleanupOrchestration".
	/// </value>
	/// <remarks>
	/// This name is used when scheduling or querying cleanup orchestrations. It identifies the orchestration type
	/// across all versions and should be combined with a version constant when registering or invoking specific versions.
	/// </remarks>
	public const string ORCHESTRATION_CLEANUP_NAME = "CleanupOrchestration";

	/// <summary>
	/// Gets the version identifier for version 2 of the cleanup orchestration with enhanced features and performance improvements.
	/// </summary>
	/// <value>
	/// The constant string value "V2".
	/// </value>
	/// <remarks>
	/// Version 2 includes improvements over the initial cleanup orchestration implementation such as better error handling,
	/// enhanced logging, and optimized batch processing for large-scale instance cleanup operations.
	/// </remarks>
	public const string ORCHESTRATION_CLEANUP_VERSION_2 = "V2";
	#endregion
}
