// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents extended query parameters for ServiceNow REST API requests.
/// </summary>
/// <remarks>
/// Extends <see cref="ServiceNowParms"/> with encoded query, pagination controls, and response customization.
/// Supports deep cloning for safe reuse in concurrent workflows.
/// </remarks>
/// <seealso cref="ServiceNowParms"/>
public sealed class ServiceNowParmsExtended : ServiceNowParms
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowParmsExtended"/> class with default values.
	/// </summary>
	/// <remarks>
	/// All properties are initialized to their default values, allowing for selective property setting after instantiation.
	/// </remarks>
	public ServiceNowParmsExtended() { }

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowParmsExtended"/> class by copying properties from a base <see cref="ServiceNowParms"/> instance.
	/// </summary>
	/// <param name="baseParms">The base <see cref="ServiceNowParms"/> instance to copy properties from.</param>
	/// <remarks>
	/// Performs a deep copy of all properties from <paramref name="baseParms"/> to ensure the new instance is independent and can be safely modified without affecting the original.
	/// </remarks>
	public ServiceNowParmsExtended(ServiceNowParms baseParms)
		: base(baseParms)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowParmsExtended"/> class with the specified encoded query string.
	/// </summary>
	/// <param name="queryString">The encoded query string used to filter ServiceNow records. Mapped to <c>sysparm_query</c>.</param>
	public ServiceNowParmsExtended(string queryString)
	{
		QueryString = queryString;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowParmsExtended"/> class by copying base parameters and setting the encoded query string.
	/// </summary>
	/// <param name="queryString">The encoded query string used to filter ServiceNow records. Mapped to <c>sysparm_query</c>.</param>
	/// <param name="baseParms">The base <see cref="ServiceNowParms"/> instance to copy common parameters from.</param>
	/// <remarks>
	/// Performs a deep copy of all properties from <paramref name="baseParms"/> to ensure the new instance is independent and can be safely modified without affecting the original.
	/// </remarks>
	public ServiceNowParmsExtended(string queryString, ServiceNowParms baseParms)
		: base(baseParms)
	{
		QueryString = queryString;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowParmsExtended"/> class by copying all property values from an existing instance.
	/// </summary>
	/// <param name="other">The <see cref="ServiceNowParmsExtended"/> instance to copy values from.</param>
	/// <remarks>
	/// Performs a deep copy of all properties, ensuring the new instance is independent of the original.
	/// Supports safe reuse and mutation in concurrent workflows.
	/// </remarks>
	public ServiceNowParmsExtended(ServiceNowParmsExtended other)
		: base(other)
	{
		ArgumentNullException.ThrowIfNull(other);

		QueryString = other.QueryString;
		Limit = other.Limit;
		Offset = other.Offset;
		NoCount = other.NoCount;
		QueryCategory = other.QueryCategory;
		SuppressPaginationHeader = other.SuppressPaginationHeader;
	}

	/// <summary>
	/// Gets or sets the encoded query string used to filter ServiceNow records.
	/// </summary>
	/// <value>The encoded query string. Mapped to <c>sysparm_query</c>.</value>
	/// <remarks>
	/// Supports ServiceNow's query syntax for multi-condition logic and dynamic filtering.
	/// Use with <see cref="Limit"/> and <see cref="Offset"/> for pagination.
	/// </remarks>
	[AliasAs("sysparm_query")]
	public string? QueryString { get; set; }

	/// <summary>
	/// Gets or sets the maximum number of records to return in the response.
	/// </summary>
	/// <value>The maximum number of records, or <see langword="null"/> to use ServiceNow's default. Mapped to <c>sysparm_limit</c>.</value>
	/// <remarks>
	/// Use with <see cref="Offset"/> to implement pagination.
	/// </remarks>
	[AliasAs("sysparm_limit")]
	public int? Limit { get; set; }

	/// <summary>
	/// Gets or sets the number of records to skip before returning results.
	/// </summary>
	/// <value>The number of records to skip, or <see langword="null"/> to use ServiceNow's default. Mapped to <c>sysparm_offset</c>.</value>
	/// <remarks>
	/// Use with <see cref="Limit"/> to implement paged queries.
	/// </remarks>
	[AliasAs("sysparm_offset")]
	public int? Offset { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether to suppress the total record count in the response.
	/// </summary>
	/// <value><see langword="true"/> to omit the total count; otherwise, <see langword="false"/>. Mapped to <c>sysparm_no_count</c>.</value>
	/// <remarks>
	/// Set to <see langword="true"/> to improve performance for large datasets.
	/// </remarks>
	[AliasAs("sysparm_no_count")]
	public bool? NoCount { get; set; }

	/// <summary>
	/// Gets or sets the query category for the request.
	/// </summary>
	/// <value>The query category, or <see langword="null"/> to use ServiceNow's default. Mapped to <c>sysparm_query_category</c>.</value>
	[AliasAs("sysparm_query_category")]
	public string? QueryCategory { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether to suppress pagination headers in the response.
	/// </summary>
	/// <value><see langword="true"/> to omit pagination headers; otherwise, <see langword="false"/>. Mapped to <c>sysparm_suppress_pagination_header</c>.</value>
	[AliasAs("sysparm_suppress_pagination_header")]
	public bool? SuppressPaginationHeader { get; set; }

	/// <summary>
	/// Creates a deep copy of the current <see cref="ServiceNowParmsExtended"/> instance.
	/// </summary>
	/// <returns>A new <see cref="ServiceNowParmsExtended"/> object with the same property values.</returns>
	/// <remarks>
	/// Ensures all mutable properties are independently cloned for safe reuse in concurrent workflows.
	/// </remarks>
	public override ServiceNowParmsExtended Clone() => new ServiceNowParmsExtended(this);
}
