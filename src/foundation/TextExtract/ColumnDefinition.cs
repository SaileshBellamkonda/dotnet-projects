// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Describes one column of the records of a template or of a template set: its name and the options of the field that fills it.
/// </summary>
/// <param name="Name">The name of the column, spelled as in the field names.</param>
/// <param name="Type">The type of the field; <see cref="FieldType.Text"/> when it declares none.</param>
/// <param name="IsList">Whether the field is declared with <c>collect</c>, so that its value is a list.</param>
/// <param name="IsKey">Whether the field is declared with <c>key</c>.</param>
/// <param name="IsRequired">Whether the field is declared with <c>required</c> in the template that provides the column.</param>
/// <param name="TemplateIndex">
/// The zero-based position of the template of a set that provides the column; <c>0</c> for a single template.
/// </param>
/// <remarks>
/// <para>
/// A column describes the field, not every cell. The cell of a typed column has the type only when its text is not empty and
/// is valid for it, and in a template set a row without a partner holds the empty text in a column of a later template, even
/// when that column is a list or has a type.
/// </para>
/// <para>
/// Equality is the structural equality of the record.
/// </para>
/// </remarks>
/// <seealso cref="TextExtractTemplate.Columns"/>
/// <seealso cref="TemplateSet.Columns"/>
public sealed record ColumnDefinition(string Name, FieldType Type, bool IsList, bool IsKey, bool IsRequired, int TemplateIndex);
