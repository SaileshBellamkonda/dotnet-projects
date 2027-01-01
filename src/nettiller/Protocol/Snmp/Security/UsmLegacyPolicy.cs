// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Refuses MD5 and DES unless the options allow them and the platform runs them. Nothing is put in their place.</summary>
internal static class UsmLegacyPolicy
{
	/// <summary>Checks the protocols of a user. It is called at the start of an operation, before anything is sent.</summary>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="DeviceUnsupportedException">A protocol is not allowed, or the platform does not provide it.</exception>
	public static void EnsureUsable(UsmUser user, SnmpOptions options, IUsmAlgorithmProvider provider)
	{
		ArgumentNullException.ThrowIfNull(user);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(provider);

		if (user.AuthProtocol == SnmpAuthProtocol.Md5)
		{
			if (!options.AllowLegacyMd5)
			{
				throw new DeviceUnsupportedException("SNMPv3 authentication with MD5 is off. Set AllowLegacyMd5 in the SNMP options to use it.");
			}

			if (provider.ProbeMd5() is { } refusal)
			{
				throw new DeviceUnsupportedException("This platform does not provide MD5, which SNMPv3 authentication with MD5 needs.", refusal);
			}
		}

		if (user.PrivProtocol == SnmpPrivProtocol.Des)
		{
			if (!options.AllowLegacyDes)
			{
				throw new DeviceUnsupportedException("SNMPv3 privacy with DES is off. Set AllowLegacyDes in the SNMP options to use it.");
			}

			if (provider.ProbeDes() is { } refusal)
			{
				throw new DeviceUnsupportedException("This platform does not provide DES, which SNMPv3 privacy with DES needs.", refusal);
			}
		}
	}
}
