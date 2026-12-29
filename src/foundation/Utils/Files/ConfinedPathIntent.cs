// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>What a caller is about to do with a path that <see cref="ConfinedPathResolver"/> resolves.</summary>
public enum ConfinedPathIntent
{
	/// <summary>Read the file or directory. Allowed and read-only roots both admit it.</summary>
	Read,

	/// <summary>Create, change, move or delete it. Only an allowed root admits it, and never inside a read-only root.</summary>
	Write,
}
