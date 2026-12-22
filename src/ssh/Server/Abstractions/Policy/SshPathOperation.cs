// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// What is done with a path.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshPathOperation
{
	/// <summary>Read the content of a file or the target of a link.</summary>
	Read = 0,

	/// <summary>Change the content of a file.</summary>
	Write = 1,

	/// <summary>Make a file, folder or link.</summary>
	Create = 2,

	/// <summary>Take it away, also as the source of a rename.</summary>
	Delete = 3,

	/// <summary>List a folder.</summary>
	List = 4,

	/// <summary>Read its attributes or the free space it lies in.</summary>
	ReadAttributes = 5,

	/// <summary>Change its attributes.</summary>
	ChangeAttributes = 6,
}
