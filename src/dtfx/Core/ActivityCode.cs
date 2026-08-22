// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Defines standardized result status codes for Durable Task Framework activity executions.
/// </summary>
/// <remarks>
/// <para>
/// This enumeration provides a consistent set of status codes that all DTFx activities in the solution should use to
/// communicate execution outcomes. The enum uses string serialization (via <see cref="StringEnumConverter"/>) to enable
/// human-readable logging, debugging, and cross-platform compatibility when status codes are serialized to JSON or other formats.
/// </para>
/// <para>
/// The enumeration intentionally uses explicit non-zero values to prevent accidental defaulting to an undefined state. This design
/// enforces that activity implementations must explicitly specify an outcome status, preventing subtle workflow bugs that could
/// arise from uninitialized or default enum values.
/// </para>
/// <para>
/// The CA1008 analyzer rule is suppressed because having a zero value would defeat the purpose of explicit status declaration.
/// All activity results must deliberately choose a status code that accurately reflects the execution outcome.
/// </para>
/// </remarks>
/// <seealso cref="ActivityResponse"/>
/// <seealso cref="ActivityResponse{T}"/>
/// <seealso href="https://learn.microsoft.com/azure/azure-functions/durable/durable-functions-overview">Durable Functions Documentation</seealso>
[SuppressMessage("Design", "CA1008:Enums should have zero value",
	Justification = "DTFx activities require explicit, non-zero codes to prevent accidental default/undefined states; this enforces strict contract compliance and avoids subtle workflow bugs.")]
[Newtonsoft.Json.JsonConverter(typeof(StringEnumConverter))]
public enum ActivityCode
{
	/// <summary>
	/// Indicates that the activity completed successfully without any errors or warnings.
	/// </summary>
	/// <remarks>
	/// Use this status code when the activity accomplished its intended operation completely and successfully.
	/// </remarks>
	Success = 1,

	/// <summary>
	/// Indicates that the activity failed due to an error or unrecoverable condition.
	/// </summary>
	/// <remarks>
	/// Use this status code when the activity encountered an error that prevented it from completing its intended operation.
	/// The error details should be provided in the <see cref="ActivityResponse.Error"/> property.
	/// </remarks>
	Failure = 2,

	/// <summary>
	/// Indicates that the requested resource, entity, or target item was not found.
	/// </summary>
	/// <remarks>
	/// Use this status code when the activity completed execution but could not find the requested resource. This is distinct
	/// from <see cref="Failure"/> as it indicates a valid execution where the target simply doesn't exist.
	/// </remarks>
	NotFound = 3,

	/// <summary>
	/// Indicates that the activity completed with partial success where some operations succeeded while others failed.
	/// </summary>
	/// <remarks>
	/// Use this status code when the activity performed multiple operations and only some succeeded. Details about which
	/// operations succeeded or failed should be provided in the <see cref="ActivityResponse.AdditionalData"/> property.
	/// </remarks>
	PartialSuccess = 4,
}
