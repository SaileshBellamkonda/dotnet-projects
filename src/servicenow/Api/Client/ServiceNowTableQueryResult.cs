// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents a ServiceNow REST API multi-record query response.
/// </summary>
/// <remarks>
/// Contains a <c>result</c> array of dictionaries mapping field names to values, supporting dynamic schemas. Field values are deserialized as <see cref="object"/> and require casting.
/// </remarks>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/rome/rest/c_TableAPI">ServiceNow Table API Documentation</seealso>
public sealed class ServiceNowTableQueryResult
{
	/// <summary>
	/// Gets or sets the records returned by the ServiceNow table query API.
	/// </summary>
	[JsonPropertyName("result")]
	public IEnumerable<Dictionary<string, object>> Result { get; set; } = [];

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
