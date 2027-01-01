// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Says whether the platform runs the legacy algorithms. A test replaces it, so that the machine does not decide the result.</summary>
internal interface IUsmAlgorithmProvider
{
	/// <summary>Gives what the platform threw when MD5 was tried.</summary>
	/// <returns><see langword="null"/> when MD5 works.</returns>
	Exception? ProbeMd5();

	/// <summary>Gives what the platform threw when DES was tried.</summary>
	/// <returns><see langword="null"/> when DES works.</returns>
	Exception? ProbeDes();
}
