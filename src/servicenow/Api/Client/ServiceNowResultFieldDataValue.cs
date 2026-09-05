// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents a ServiceNow record's fields as a dictionary mapping field names to <see cref="ServiceNowFieldData"/> values.
/// </summary>
/// <remarks>
/// <para>
/// Used when <see cref="ServiceNowEnums.DisplayValuePreference"/> is set to <see cref="ServiceNowEnums.DisplayValuePreference.All"/>,
/// returning both the raw value and human-readable display value for each field.
/// </para>
/// </remarks>
public sealed class ServiceNowResultFieldDataValue : ServiceNowResult<ServiceNowFieldData>
{
}
