// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// The columns of a template set and the plan for joining the records of its templates.
/// </summary>
/// <remarks>
/// <para>
/// The layout is computed once when the set is created and never changes. A set of one template has the columns of that
/// template and no join; so has a set of several templates whose later templates add no column.
/// </para>
/// </remarks>
/// <param name="Columns">The joined columns in order: the first template's fields, then the new fields of each later template.</param>
/// <param name="Definitions">
/// One description per column, in the order of <paramref name="Columns"/>, taken from the template that provides the column;
/// a read-only list.
/// </param>
/// <param name="BaseKeyIndices">The positions, in the first template, of its key fields in declaration order.</param>
/// <param name="Joins">One join per later template, in template order; empty when no template adds a column.</param>
internal sealed record SetLayout(FieldNameIndex Columns, IReadOnlyList<ColumnDefinition> Definitions, int[] BaseKeyIndices, TemplateJoin[] Joins);
