// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>A user as the steps return it.</summary>
/// <param name="Found">Whether the user is there.</param>
/// <param name="User">The user, or <see langword="null"/>.</param>
public sealed record EntraUserResultV1(
	bool Found,
	EntraUserV1? User) : BaseResult;
