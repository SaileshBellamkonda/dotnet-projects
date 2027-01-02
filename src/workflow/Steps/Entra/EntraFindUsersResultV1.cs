// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>The users that were found.</summary>
/// <param name="Users">The users of allowed domains.</param>
/// <param name="Truncated">Whether a limit left users out.</param>
public sealed record EntraFindUsersResultV1(
	IReadOnlyList<EntraUserV1> Users,
	bool Truncated) : BaseResult;
