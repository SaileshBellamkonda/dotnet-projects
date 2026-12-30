// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>What a write did.</summary>
/// <param name="UserId">The object id of the user.</param>
/// <param name="Changed">Whether the step changed something; <see langword="false"/> when the wanted state already held.</param>
public sealed record EntraWriteResultV1(
	string UserId,
	bool Changed) : BaseResult;
