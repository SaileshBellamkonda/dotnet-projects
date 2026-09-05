// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Encapsulates <c>sysparm_*</c> query parameters for ServiceNow REST API requests.
/// </summary>
/// <remarks>
/// <para>
/// Provides strongly-typed model for ServiceNow query parameters. All properties are mapped via <see cref="AliasAsAttribute"/> for Refit serialization.
/// </para>
/// <para>
/// Supports deep cloning via <see cref="Clone"/> for safe parameter reuse in multi-request scenarios.
/// </para>
/// </remarks>
/// <seealso href="https://developer.servicenow.com/dev.do#!/reference/api/zurich/rest/c_TableAPI"/>
public class ServiceNowParms
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowParms"/> class.
	/// </summary>
	public ServiceNowParms()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceNowParms"/> class by performing a deep copy of <paramref name="other"/>.
	/// </summary>
	/// <param name="other">The <see cref="ServiceNowParms"/> instance to copy. Must not be <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="other"/> is <see langword="null"/>.</exception>
	public ServiceNowParms(ServiceNowParms other)
	{
		ArgumentNullException.ThrowIfNull(other);

		DisplayValuePreference = other.DisplayValuePreference;
		InputUsesDisplayValue = other.InputUsesDisplayValue;
		ExcludeReferenceLink = other.ExcludeReferenceLink;
		Fields = other.Fields?.ToList();
		QueryNoDomain = other.QueryNoDomain;
		View = other.View;
	}

	/// <summary>Gets or sets the display value preference for reference fields.</summary>
	/// <value>
	/// A <see cref="ServiceNowEnums.DisplayValuePreference"/> enum value: <see cref="ServiceNowEnums.DisplayValuePreference.True"/> for display values,
	/// <see cref="ServiceNowEnums.DisplayValuePreference.False"/> for sys_id values, or <see cref="ServiceNowEnums.DisplayValuePreference.All"/> for both.
	/// Defaults to <see langword="null"/>, which applies ServiceNow's instance-level default.
	/// </value>
	/// <remarks>
	/// Controls whether reference fields return human-readable display values, raw sys_id values, or both.
	/// Maps to the <c>sysparm_display_value</c> query parameter.
	/// </remarks>
	[AliasAs("sysparm_display_value")]
	public ServiceNowEnums.DisplayValuePreference? DisplayValuePreference { get; set; }

	/// <summary>Gets or sets whether input fields accept display values instead of sys_id values.</summary>
	/// <value>A nullable <see cref="bool"/>: <see langword="true"/> to accept display values for input; <see langword="false"/> to require sys_id values; <see langword="null"/> to use ServiceNow's instance default.</value>
	/// <remarks>
	/// When <see langword="true"/>, ServiceNow API updates accept display values for reference fields, simplifying integration with external systems.
	/// </remarks>
	[AliasAs("sysparm_input_display_value")]
	public bool? InputUsesDisplayValue { get; set; }

	/// <summary>Gets or sets whether to exclude reference link fields from API responses.</summary>
	/// <value>A nullable <see cref="bool"/>: <see langword="true"/> to exclude reference links; <see langword="false"/> to include them; <see langword="null"/> to use ServiceNow's instance default.</value>
	/// <remarks>
	/// Excluding reference links reduces payload size and prevents exposure of internal REST API URLs.
	/// </remarks>
	[AliasAs("sysparm_exclude_reference_link")]
	public bool? ExcludeReferenceLink { get; set; }

	/// <summary>Gets or sets the list of fields to include in API responses.</summary>
	/// <value>An <see cref="IEnumerable{T}"/> of field names, or <see langword="null"/> to include all fields.</value>
	/// <remarks>
	/// Specifying fields reduces payload size and improves performance. Null returns all fields.
	/// </remarks>
	[AliasAs("sysparm_fields")]
	public IEnumerable<string>? Fields { get; set; }

	/// <summary>Gets or sets whether to disable domain separation in queries.</summary>
	/// <value>
	/// A nullable <see cref="bool"/> where <see langword="true"/> disables domain separation, <see langword="false"/> enforces it, and <see langword="null"/> uses default behavior.
	/// </value>
	/// <remarks>
	/// Disabling domain separation allows cross-domain queries. Use with caution in multi-tenant environments.
	/// </remarks>
	[AliasAs("sysparm_query_no_domain")]
	public bool? QueryNoDomain { get; set; }

	/// <summary>Gets or sets the view name for response formatting.</summary>
	/// <value>A <see cref="string"/> containing the view name, or <see langword="null"/> for default view.</value>
	/// <remarks>
	/// Specifies which ServiceNow UI view to use for formatting API responses. Views control field selection and layout.
	/// </remarks>
	[AliasAs("sysparm_view")]
	public string? View { get; set; }

	/// <summary>
	/// Creates a deep copy of the current <see cref="ServiceNowParms"/> instance.
	/// </summary>
	/// <returns>A new <see cref="ServiceNowParms"/> object with the same property values.</returns>
	/// <remarks>
	/// Mutable reference types (e.g., <see cref="Fields"/>) are deeply cloned to ensure independence from the original instance.
	/// </remarks>
	public virtual ServiceNowParms Clone() => new ServiceNowParms(this);
}
