// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents the detailed response structure returned by the ServiceNow Import Set API after a bulk data import operation.
/// </summary>
/// <remarks>
/// <para>
/// This class models the top-level response from ServiceNow's Import Set API, which is used to ingest, stage, and transform external data into ServiceNow tables.
/// Import Sets provide a robust mechanism for:
/// <list type="bullet">
///   <item>Bulk loading data from external sources (CSV, integrations, etc.)</item>
///   <item>Staging data in temporary tables for validation and transformation</item>
///   <item>Mapping and transforming staged data into target ServiceNow tables using transform maps</item>
///   <item>Capturing per-record processing results, including errors and target record references</item>
/// </list>
/// </para>
/// <para>
/// The import process typically follows these phases:
/// <list type="number">
///   <item>Data is loaded into a staging table (see <see cref="StagingTable"/>)</item>
///   <item>Transform maps process the staged data into one or more target tables</item>
///   <item>Each record's processing result is captured in the <see cref="Result"/> collection</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Tracking the status and outcome of a bulk import operation</item>
///   <item>Auditing which records succeeded or failed and why</item>
///   <item>Correlating import set numbers with subsequent ServiceNow operations</item>
/// </list>
/// </para>
/// <para>
/// Integration notes:
/// <list type="bullet">
///   <item>Always check the <see cref="Result"/> collection for per-record errors or warnings</item>
///   <item>The <see cref="ImportSet"/> property can be used to query import set logs or monitor progress in ServiceNow</item>
///   <item>Staging table names are environment-specific and may be configured by ServiceNow administrators</item>
/// </list>
/// </para>
/// <para>
/// <b>Related Types:</b>
/// <list type="bullet">
///   <item><see cref="ServiceNowImportSetResultItem"/>: Represents the result of processing an individual record.</item>
/// </list>
/// </para>
/// <para>
/// For more information, see <see href="https://docs.servicenow.com/bundle/utah-application-development/page/integrate/import-sets/concept/c_ImportSets.html">ServiceNow Import Sets Documentation</see>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Example: Deserializing a ServiceNow import set response
/// var response = JsonSerializer.Deserialize&lt;ServiceNowImportSetResponse&gt;(json);
/// foreach (var item in response.Result)
/// {
///     Console.WriteLine($&quot;Target: {item.DisplayValue}, Status: {item.Status}&quot;);
/// }
/// </code>
/// </example>
/// <seealso cref="ServiceNowImportSetResultItem"/>
/// <seealso href="https://docs.servicenow.com/bundle/utah-application-development/page/integrate/import-sets/concept/c_ImportSets.html"/>
public sealed class ServiceNowImportSetResponse
{
	/// <summary>
	/// Gets or sets the import set number or identifier assigned by ServiceNow.
	/// This identifier can be used to track and reference the import operation for monitoring, troubleshooting, or subsequent operations.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This property is mapped from the JSON "import_set" field using <see cref="JsonPropertyNameAttribute"/>.
	/// </para>
	/// <para>
	/// The import set identifier is unique per import operation and can be used to correlate logs, monitor progress, or retrieve import set logs from ServiceNow.
	/// </para>
	/// </remarks>
	/// <value>
	/// A <see langword="string"/> containing the import set number or unique identifier.
	/// </value>
	/// <example>
	/// <code>
	/// var importSet = response.ImportSet;
	/// </code>
	/// </example>
	[JsonPropertyName("import_set")]
	[JsonRequired]
	public string ImportSet { get; set; } = default!;

	/// <summary>
	/// Gets or sets the name of the staging table where the imported data was initially loaded.
	/// The staging table acts as an intermediate storage before data transformation and insertion into the target ServiceNow tables.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This property is mapped from the JSON "staging_table" field using <see cref="JsonPropertyNameAttribute"/>.
	/// </para>
	/// <para>
	/// The staging table is typically named with a "u_import_" prefix followed by the table identifier. The name may vary depending on ServiceNow configuration and environment.
	/// </para>
	/// </remarks>
	/// <value>
	/// A <see langword="string"/> containing the staging table name.
	/// </value>
	/// <example>
	/// <code>
	/// var stagingTable = response.StagingTable;
	/// </code>
	/// </example>
	[JsonPropertyName("staging_table")]
	[JsonRequired]
	public string StagingTable { get; set; } = default!;

	/// <summary>
	/// Gets the collection of individual result items representing the outcome of each record processed during the import set operation.
	/// Each item contains status information, target record details, and any error messages.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This property is mapped from the JSON "result" field using <see cref="JsonPropertyNameAttribute"/>.
	/// </para>
	/// <para>
	/// The collection is populated using <see cref="JsonObjectCreationHandling.Populate"/> to ensure proper deserialization of the array into the <see cref="IList{T}"/> of <see cref="ServiceNowImportSetResultItem"/>.
	/// </para>
	/// <para>
	/// Each <see cref="ServiceNowImportSetResultItem"/> provides detailed information about the processing of an individual record, including transformation status, errors, and links to the created or updated ServiceNow records.
	/// </para>
	/// <para>
	/// A body without the member leaves the list empty. A body that holds <c>"result": null</c> is refused with a <see cref="System.Text.Json.JsonException"/> while it is read.
	/// </para>
	/// </remarks>
	/// <value>
	/// An <see cref="IList{T}"/> of <see cref="ServiceNowImportSetResultItem"/> containing processing results for each imported record.
	/// </value>
	/// <example>
	/// <code>
	/// foreach (var result in response.Result)
	/// {
	///     if (result.Status == "error")
	///         Console.WriteLine(result.ErrorMessage);
	/// }
	/// </code>
	/// </example>
	[JsonPropertyName("result")]
	[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
	[JsonInclude]
	public IList<ServiceNowImportSetResultItem> Result
	{
		get;
		// The serializer is the only caller: the setter exists so that a null in the body fails here, with a message that names the member.
		internal set => field = value ?? throw new System.Text.Json.JsonException("The import set response holds \"result\": null where a list of results is expected.");
	} = [];
}
