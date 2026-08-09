// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// A list of records with loading and empty states, selection with bulk actions, sorting that the caller carries out,
/// "load more" and one card per record on a phone.
/// </summary>
/// <typeparam name="TItem">The type of the records.</typeparam>
/// <remarks>
/// <para>
/// The records are reached only through the functions of the columns and of the parameters, never by reflection, so
/// trimming asks nothing of their type.
/// </para>
/// </remarks>
public partial class RecordTable<TItem>
{
}
