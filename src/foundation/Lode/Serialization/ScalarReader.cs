// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Reads one value from another form.
/// </summary>
/// <typeparam name="TSource">The form read from.</typeparam>
/// <typeparam name="T">The type read.</typeparam>
/// <param name="source">The source.</param>
/// <param name="value">The object.</param>
/// <returns><see langword="false"/> when the source does not fit the type.</returns>
internal delegate bool ScalarReader<in TSource, T>(TSource source, [MaybeNullWhen(false)] out T value);
