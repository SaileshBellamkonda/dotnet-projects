// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The result of <c>Files/Extract</c>.</summary>
/// <param name="Destination">The full path of the destination.</param>
/// <param name="EntryCount">The number of files written.</param>
/// <param name="ByteCount">The bytes written.</param>
public sealed record FileExtractResultV1(
	string Destination,
	int EntryCount,
	long ByteCount) : BaseResult;
