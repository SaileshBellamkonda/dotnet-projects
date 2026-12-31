// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// A function of the program that documents may call.
/// </summary>
/// <param name="arguments">The values of the arguments.</param>
/// <param name="cancellationToken">A <see cref="CancellationToken"/> that is cancelled when the time for host functions is spent.</param>
/// <returns>A <see cref="ValueTask{TResult}"/> that returns the value of the call.</returns>
public delegate ValueTask<LodeNode> LodeHostFunction(IReadOnlyList<LodeNode> arguments, CancellationToken cancellationToken);
