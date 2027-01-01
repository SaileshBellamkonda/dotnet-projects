// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Annotations;

/// <summary>
/// Specifies the kinds of effect that code may have on, or take from, what is outside its arguments.
/// </summary>
[Flags]
public enum EffectKinds
{
	/// <summary>
	/// No effect: the code is pure.
	/// </summary>
	None = 0,

	/// <summary>
	/// Reads or writes a database.
	/// </summary>
	Database = 1 << 0,

	/// <summary>
	/// Communicates over a network.
	/// </summary>
	Network = 1 << 1,

	/// <summary>
	/// Reads or writes the file system.
	/// </summary>
	FileSystem = 1 << 2,

	/// <summary>
	/// Reads or writes state that outlives the call, such as the environment, the console or mutable static state.
	/// </summary>
	ExternalState = 1 << 3,

	/// <summary>
	/// Reads the clock.
	/// </summary>
	Clock = 1 << 4,

	/// <summary>
	/// Draws random values, including new GUIDs.
	/// </summary>
	Randomness = 1 << 5,

	/// <summary>
	/// Starts or controls a process.
	/// </summary>
	Process = 1 << 6,

	/// <summary>
	/// Any effect: the code is not described further.
	/// </summary>
	Unknown = 1 << 7,
}
