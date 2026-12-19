// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// How an operation ended without an error.
/// </summary>
/// <typeparam name="T">The result of the work.</typeparam>
/// <param name="Executed">Whether the work ran; <see langword="false"/> for a dry run.</param>
/// <param name="Value">The result of the work, or the default value when it did not run.</param>
/// <param name="PlannedText">The planned text of a dry run, otherwise <see langword="null"/>.</param>
[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
public readonly record struct DeviceOperationOutcome<T>(bool Executed, T? Value, string? PlannedText);
