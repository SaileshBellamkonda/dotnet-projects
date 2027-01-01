// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// The member uses that reach the network.
/// </summary>
internal static class NetworkUses
{
	/// <summary>
	/// Says whether a use reaches the network.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public static bool Matches(MemberUse use)
		=> use.IsOn("System.Net", "Dns")
		|| TypeNames.DerivesFrom(use.CalledOn, "System.Net.Http", "HttpClient")
		|| TypeNames.DerivesFrom(use.CalledOn, "System.Net.Sockets", "Socket")
		|| TypeNames.DerivesFrom(use.CalledOn, "System.Net.Sockets", "TcpClient")
		|| TypeNames.DerivesFrom(use.CalledOn, "System.Net.Sockets", "UdpClient");
}
