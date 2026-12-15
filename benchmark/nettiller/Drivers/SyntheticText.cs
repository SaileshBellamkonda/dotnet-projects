// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers;

/// <summary>Writes the device text that the benchmarks match against. Every value in it is invented here; none comes from a recording.</summary>
internal static class SyntheticText
{
	/// <summary>The median size of a recorded output, in characters.</summary>
	public const int MEDIAN = 600;

	/// <summary>The size nine recorded outputs in ten stay below.</summary>
	public const int LARGE = 2_300;

	/// <summary>The size of the largest recorded output.</summary>
	public const int LARGEST = 93_000;

	/// <summary>A configuration of several megabytes.</summary>
	public const int CONFIGURATION = 4 * 1024 * 1024;

	/// <summary>Writes the reply of a status command: interface blocks, ended by a prompt.</summary>
	/// <param name="length">The length to reach, in characters.</param>
	/// <returns>The text.</returns>
	public static string Reply(int length)
	{
		StringBuilder text = new("show interfaces\n");
		for (int port = 0; text.Length < length; port++)
		{
			text.Append(CultureInfo.InvariantCulture, $"Ethernet{port} is up, line protocol is up\n  Hardware is Fast Ethernet, address is 0200.5e00.{port % 10_000:D4}\n  Description: example uplink {port}\n");
			text.Append(CultureInfo.InvariantCulture, $"  MTU 1500 bytes, BW 100000 Kbit/sec\n     {port * 17} packets input, {port * 1301} bytes, 0 no buffer\n     0 input errors, 0 CRC, 0 frame\n");
		}

		return text.Append("lab-switch-01#").ToString();
	}

	/// <summary>Writes a configuration: interface and routing blocks with a few lines that hold an invented secret.</summary>
	/// <param name="length">The length to reach, in characters.</param>
	/// <returns>The text.</returns>
	public static string Configuration(int length)
	{
		StringBuilder text = new("! Uptime is 4 weeks, 2 days\nhostname lab-switch-01\nenable secret 9 example-value-000\nsnmp-server community example-community RO\n");
		for (int block = 0; text.Length < length; block++)
		{
			text.Append(CultureInfo.InvariantCulture, $"interface Ethernet{block}\n description uplink {block}\n ip address 192.0.2.{block % 254} 255.255.255.0\n no shutdown\n!\n");
			text.Append(CultureInfo.InvariantCulture, $"ip access-list extended EXAMPLE-{block}\n permit tcp 198.51.100.0 0.0.0.255 any eq 443\n deny ip any any log\n!\n");
			if (block % 50 == 0)
			{
				text.Append(CultureInfo.InvariantCulture, $"username operator{block} secret 5 example-value-{block}\n neighbor 203.0.113.9 password 7 example-value-{block}\n key chain EXAMPLE\n  key 1\n   key-string example-value\n!\n");
			}
		}

		return text.Append("end\n").ToString();
	}
}
