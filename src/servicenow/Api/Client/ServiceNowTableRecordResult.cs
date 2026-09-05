// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents the deserialized response for single-record ServiceNow REST API operations.
/// </summary>
/// <remarks>
/// Models the JSON response from ServiceNow table API endpoints for create, update, or retrieve operations. Supports dynamic access to record fields as key-value pairs.
/// </remarks>
/// <example>
/// <code>
/// // Example: Deserialize a ServiceNow create response
/// var result = JsonSerializer.Deserialize&lt;ServiceNowTableRecordResult&gt;(json);
/// var sysId = result.Result["sys_id"]?.ToString();
/// var shortDescription = result.Result["short_description"]?.ToString();
/// </code>
/// </example>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API documentation</seealso>
/// <seealso cref="ServiceNowTableQueryResult"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection during JSON deserialization by System.Text.Json and is not directly constructed in user code. Suppression is justified to avoid false positives in static analysis.")]
public sealed class ServiceNowTableRecordResult
{
	/// <summary>
	/// Gets the result data from the ServiceNow API response.
	/// </summary>
	/// <value>A <see cref="Dictionary{TKey, TValue}"/> mapping field names to their values for the ServiceNow record.</value>
	/// <remarks>
	/// Contains all fields returned by the ServiceNow table API. Values may be <see cref="string"/>, <see cref="int"/>, <see cref="bool"/>, or <see langword="null"/> depending on the table schema.
	/// </remarks>
	[JsonPropertyName("result")]
	[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
	public Dictionary<string, object> Result { get; } = [];

	/// <summary>
	/// Gets or sets any additional properties returned in the ServiceNow API response that are not part of the standard schema.
	/// This allows for capturing custom fields or metadata that may be included in the response.
	/// </summary>
	/// <value>The members of the response beside <c>result</c>, empty when there is none. The serializer needs the setter to fill it.</value>
	[JsonExtensionData]
	[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
	[SuppressMessage("Usage", "CA2227:Collection properties should be read only",
		Justification = "The source-generated serializer leaves extension data empty when the property has no setter.")]
	public Dictionary<string, JsonElement> AdditionalProperties { get; set; } = [];
}
