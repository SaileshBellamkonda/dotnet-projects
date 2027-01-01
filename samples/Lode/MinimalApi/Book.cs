// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Sample.MinimalApi;

/// <summary>
/// A book, the value that the API reads and writes.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Title">The title.</param>
/// <param name="Published">The day of publication.</param>
/// <param name="Tags">Free-form labels.</param>
internal sealed record Book(int Id, string Title, DateOnly Published, IReadOnlyList<string> Tags);

/// <summary>
/// The Lode metadata of the API, written by the source generator.
/// </summary>
[LodeSerializable(typeof(Book))]
internal sealed partial class BookContext : LodeSerializerContext;
