// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Serialization;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Provides enumeration types for ServiceNow API request parameters.
/// </summary>
/// <remarks>
/// <para>
/// Groups ServiceNow-specific enumerations used in query parameters and response configuration.
/// </para>
/// </remarks>
public static class ServiceNowEnums
{
	/// <summary>
	/// Specifies how reference field values are returned by the ServiceNow API.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Controls whether reference fields in API responses return raw sys_id values, human-readable display values, or both.
	/// Maps to the <c>sysparm_display_value</c> query parameter.
	/// </para>
	/// </remarks>
	public enum DisplayValuePreference
	{
		/// <summary>Returns human-readable display values for reference fields.</summary>
		[EnumMember(Value = "true")]
		True,

		/// <summary>Returns raw sys_id values for reference fields.</summary>
		[EnumMember(Value = "false")]
		False,

		/// <summary>Returns both the raw value and human-readable display value for reference fields.</summary>
		[EnumMember(Value = "all")]
		All
	}
}
