// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// What an operation used of its limits before it loaded a schema.
/// </summary>
/// <param name="Imports">The documents that it loaded.</param>
/// <param name="Bytes">The bytes of input that it read.</param>
/// <param name="ResolveTime">The time that it spent in resolvers.</param>
internal readonly record struct Spent(int Imports, long Bytes, TimeSpan ResolveTime);
