// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.LogMgmt.Samples.Database;

/// <summary>Where a sample that signs in without a password may listen.</summary>
public static class SampleAddresses
{
	/// <summary>Tells whether every address is of this machine only.</summary>
	/// <param name="urls">Addresses separated by semicolons, as the <c>urls</c> setting holds them.</param>
	/// <returns><see langword="true"/> when there is an address and each is a loopback address.</returns>
	public static bool AreLoopback(string? urls)
	{
		string[] addresses = (urls ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries);

		return addresses.Length > 0 && addresses.All(static address => Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)
			&& (uri.Host == "localhost" || (IPAddress.TryParse(uri.Host.Trim('[', ']'), out IPAddress? ip) && IPAddress.IsLoopback(ip))));
	}
}
