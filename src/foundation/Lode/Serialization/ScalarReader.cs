// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Reads one kind of value.
/// </summary>
/// <typeparam name="T">The type read.</typeparam>
/// <param name="node">The value.</param>
/// <param name="value">The object.</param>
/// <returns><see langword="false"/> when the value does not fit the type.</returns>
internal delegate bool ScalarReader<T>(LodeNode node, [MaybeNullWhen(false)] out T value);
