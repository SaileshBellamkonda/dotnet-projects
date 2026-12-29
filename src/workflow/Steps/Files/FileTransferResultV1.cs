// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The result of <c>Files/Copy</c> and <c>Files/Move</c>.</summary>
/// <param name="Destination">The full path of the destination.</param>
/// <param name="AlreadyDone">Whether the destination already held the content, so that nothing was written.</param>
public sealed record FileTransferResultV1(
	string Destination,
	bool AlreadyDone) : BaseResult;
