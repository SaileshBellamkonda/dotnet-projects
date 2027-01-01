// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// The kinds of effect as the analyzer reads them from a declaration: the names and numbers of the annotations package's
/// <c>EffectKinds</c>, which the analyzer cannot reference.
/// </summary>
[Flags]
internal enum DeclaredEffects
{
	/// <summary>No effect.</summary>
	None = 0,

	/// <summary>A database.</summary>
	Database = 1 << 0,

	/// <summary>The network.</summary>
	Network = 1 << 1,

	/// <summary>The file system.</summary>
	FileSystem = 1 << 2,

	/// <summary>State that outlives the call.</summary>
	ExternalState = 1 << 3,

	/// <summary>The clock.</summary>
	Clock = 1 << 4,

	/// <summary>Random values.</summary>
	Randomness = 1 << 5,

	/// <summary>A process.</summary>
	Process = 1 << 6,

	/// <summary>Any effect.</summary>
	Unknown = 1 << 7,
}
