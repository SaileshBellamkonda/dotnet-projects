// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The result of <c>Files/Archive</c>.</summary>
/// <param name="Destination">The full path of the archive.</param>
/// <param name="EntryCount">The number of files in the archive.</param>
/// <param name="ByteCount">The size of the archive in bytes.</param>
public sealed record FileArchiveResultV1(
	string Destination,
	int EntryCount,
	long ByteCount) : BaseResult;
