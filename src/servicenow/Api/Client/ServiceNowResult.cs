// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Represents a ServiceNow record's fields as a dictionary mapping field names to typed values.
/// </summary>
/// <typeparam name="T">The type of the field values contained in the dictionary.</typeparam>
/// <remarks>
/// <para>
/// Serves as the base type for strongly-typed ServiceNow record result dictionaries.
/// Use <see cref="ServiceNowResultStringValue"/> for flat string value responses, or
/// <see cref="ServiceNowResultFieldDataValue"/> for responses including both value and display value.
/// </para>
/// <para>
/// This type is a dictionary on purpose: one ServiceNow row is a field name mapped to a value, a row has no fixed set of members,
/// and every consumer indexes it by field name. It stays unsealed because <see cref="ServiceNowResultFieldDataValue"/> derives from it, and the
/// source-generated JSON context reads and writes it as a dictionary. A type that is not a dictionary would need a custom converter and a
/// different syntax at every call site.
/// </para>
/// </remarks>
public class ServiceNowResult<T> : Dictionary<string, T>
{
}
