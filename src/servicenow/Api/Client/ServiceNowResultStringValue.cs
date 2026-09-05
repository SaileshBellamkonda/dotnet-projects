// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents a ServiceNow record's fields as a dictionary mapping field names to their string values.
/// </summary>
/// <remarks>
/// <para>
/// Used when <see cref="ServiceNowEnums.DisplayValuePreference"/> is set to
/// <see cref="ServiceNowEnums.DisplayValuePreference.True"/> or <see cref="ServiceNowEnums.DisplayValuePreference.False"/>,
/// returning a flat map of field names to string values.
/// </para>
/// </remarks>
public sealed class ServiceNowResultStringValue : Dictionary<string, string>
{
}
