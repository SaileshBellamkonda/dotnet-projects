// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents a single result item from a ServiceNow Import Set operation.
/// </summary>
/// <remarks>
/// Captures import outcome metadata including transformation status, target table, and error details. All properties nullable. Check <c>Status</c> and <c>ErrorMessage</c> for error handling.
/// </remarks>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_ImportSetAPI">ServiceNow Import Set API Documentation</seealso>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_ImportSetAPI">ServiceNow Import Set API Reference</seealso>
public sealed class ServiceNowImportSetResultItem
{
	/// <summary>
	/// Gets or sets the transform map name that was used to process this record.
	/// Transform maps define the mapping rules between staging table fields
	/// and target table fields, including data validation and transformation logic.
	/// </summary>
	/// <remarks>
	/// This property is mapped from the JSON "transform_map" field using <see cref="JsonPropertyNameAttribute"/>.
	/// Transform maps are configured in ServiceNow to handle the data conversion process.
	/// </remarks>
	[JsonPropertyName("transform_map")]
	public string? TransformMap { get; set; }

	/// <summary>
	/// Gets or sets the name of the target ServiceNow table where the record was processed.
	/// This is the destination table that the staging record was transformed into,
	/// such as "incident", "change_request", or custom table names.
	/// </summary>
	/// <remarks>
	/// This property is mapped from the JSON "table" field using <see cref="JsonPropertyNameAttribute"/>.
	/// The table name corresponds to ServiceNow's internal table identifiers.
	/// </remarks>
	[JsonPropertyName("table")]
	public string? Table { get; set; }

	/// <summary>
	/// Gets or sets the display name field identifier for the target record.
	/// This indicates which field in the target table serves as the primary display field,
	/// typically used for user-friendly record identification.
	/// </summary>
	/// <remarks>
	/// This property is mapped from the JSON "display_name" field using <see cref="JsonPropertyNameAttribute"/>.
	/// Usually corresponds to fields like "number" for incidents or "short_description" for other records.
	/// </remarks>
	[JsonPropertyName("display_name")]
	public string? DisplayName { get; set; }

	/// <summary>
	/// Gets or sets the actual display value of the target record.
	/// This is the human-readable identifier for the record, such as the incident number
	/// or change request title, making it easy to identify the processed record.
	/// </summary>
	/// <remarks>
	/// This property is mapped from the JSON "display_value" field using <see cref="JsonPropertyNameAttribute"/>.
	/// Provides the actual value of the field specified in <see cref="DisplayName"/>.
	/// </remarks>
	[JsonPropertyName("display_value")]
	public string? DisplayValue { get; set; }

	/// <summary>
	/// Gets or sets the REST API link to the target record in ServiceNow.
	/// This URL can be used to directly access the created or updated record
	/// via subsequent REST API calls for further operations.
	/// </summary>
	/// <remarks>
	/// This property is mapped from the JSON "record_link" field using <see cref="JsonPropertyNameAttribute"/>.
	/// The URL follows ServiceNow's REST API format for record access.
	/// </remarks>
	[JsonPropertyName("record_link")]
	public string? RecordLink { get; set; }

	/// <summary>
	/// Gets or sets the processing status of the import operation for this record.
	/// Common values include "inserted" for new records, "updated" for existing records,
	/// "error" for failed operations, or "ignored" for records that didn't meet criteria.
	/// </summary>
	/// <remarks>
	/// This property is mapped from the JSON "status" field using <see cref="JsonPropertyNameAttribute"/>.
	/// When the status is "error", check <see cref="ErrorMessage"/> for detailed failure information.
	/// </remarks>
	[JsonPropertyName("status")]
	public string? Status { get; set; }

	/// <summary>
	/// Gets or sets the unique system identifier (sys_id) of the target record.
	/// This is ServiceNow's internal unique identifier for the record and can be used
	/// for direct record access and relationship establishment.
	/// </summary>
	/// <remarks>
	/// This property is mapped from the JSON "sys_id" field using <see cref="JsonPropertyNameAttribute"/>.
	/// The sys_id is a 32-character globally unique identifier used throughout ServiceNow.
	/// </remarks>
	[JsonPropertyName("sys_id")]
	public string? SysId { get; set; }

	/// <summary>
	/// Gets or sets the error message that occurred during import processing, if any.
	/// This provides detailed information about validation failures, transformation errors,
	/// or other issues that prevented successful record processing.
	/// </summary>
	/// <remarks>
	/// This property is mapped from the JSON "error_message" field using <see cref="JsonPropertyNameAttribute"/>.
	/// Only populated when <see cref="Status"/> indicates an error condition.
	/// </remarks>
	[JsonPropertyName("error_message")]
	public string? ErrorMessage { get; set; }
}
