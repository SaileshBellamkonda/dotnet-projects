// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Which reply of the device an <see cref="ErrorPattern"/> is evaluated against.
/// </summary>
public enum ErrorScope
{
	/// <summary>The reply to one configuration line.</summary>
	ConfigLine = 0,

	/// <summary>The reply to the commit command.</summary>
	Commit = 1,

	/// <summary>The reply to the save command.</summary>
	Save = 2,

	/// <summary>The first line of the reply to the command that displays a configuration; a match means the device refused the command and the reply is not a configuration.</summary>
	Retrieval = 3,
}
