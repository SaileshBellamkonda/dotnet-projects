// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Drivers.Cisco;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the configuration hash of texts that hold the volatile lines of the four Cisco families (IOS, IOS XR, NX-OS and ASA) mixed with stable lines, written in the shape the device prints them, in other letter case, with look-alikes that must stay, and mixed
/// across the families, for the device types of the Cisco platforms and the ones that are not (<see cref="ConfigHashMatrixTests"/> holds the corpus of the matrix), with the Cisco drivers in the host and without them.
/// </summary>
/// <remarks>
/// <para>
/// The literals of the first theory come from the code as it stood before the Cisco rules moved into the Cisco package, where the rows of the four families were built-in patterns of the core and the table of the core resolved the Cisco device types: each text was
/// normalized by the container of a host with the default drivers at the base commit of that move, once, for every device type below. With the drivers in the host (the container of <c>AddNetTiller</c> that adds the Linux, Arista and Cisco drivers, the three families whose rows the base host held next to the Cisco ones, and the container of the umbrella
/// package that adds every driver) the hash is that literal for every device type: <c>cisco_ios</c>, <c>cisco_xe</c>, <c>cisco_ioswlc</c> and the names that start with <c>cisco_ios</c> (<c>cisco_ios_lab</c>, <c>cisco_iosxr</c>) resolve to the IOS family, <c>cisco_xr</c>
/// to IOS XR, <c>cisco_nxos</c> to NX-OS, <c>cisco_asa</c> and <c>cisco_ftd</c> to the ASA, an unknown and an absent device type to the family that applies every family, and the device types of other platforms keep their own families. The matrix is not
/// extended with the texts because its counts are part of what it guards.
/// </para>
/// <para>
/// Without the drivers (a normalizer made with <see cref="ConfigNormalizer(ConfigNormalizerOptions?)"/> and the normalizer of a container that holds no vendor driver) no rule of a Cisco family exists and the Cisco device types resolve to the family that applies every
/// family, as an unknown one does, and the core holds no family rule of a vendor: the lines of the four families are <b>kept</b> and only the patterns that every platform shares are applied to them. The hash of a Cisco text that holds a volatile line therefore differs
/// from the one with the drivers. The literals of this second theory are observations of the code: for the texts of NX-OS and the mixed texts they equal the
/// hashes of the device type without patterns of its own (the <c>_NONE</c> literals of the first theory), because that is all the container without a vendor driver applies to any device type; they move when a pattern becomes shared.
/// </para>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashCiscoCaseTests
{

	private const string IOS_1 = "Building configuration...\n\nCurrent configuration : 2048 bytes\n!\n! Last configuration change at 12:34:56 UTC Mon Jan  1 2030 by admin\n! NVRAM config last updated at 12:34:57 UTC Mon Jan  1 2030 by admin\n!\nversion 15.2\nhostname edge-r1\n!\nntp clock-period 17179869\nntp server 192.0.2.1\n!\ninterface GigabitEthernet0/0\n description uplink\n ip address 192.0.2.2 255.255.255.0\n!\nend\nUsing 2048 out of 262144 bytes";

	private const string IOS_2 = "  BUILDING CONFIGURATION...  \ncurrent configuration : 512 BYTES\n  ! LAST CONFIGURATION CHANGE AT 01:02:03 PST TUE FEB 29 2028 BY Oper_1\n! No configuration change since last restart\n  !nvram config LAST updated at 01:02:03 PST Tue Feb 29 2028\nhostname lab-sw\n NTP CLOCK-PERIOD 5  \n  using 100 out of 200 bytes compressed\nend";

	private const string IOS_3 = "hostname edge-r1\n! Last configuration change at midnight\n!Last configuration change at 12:34:56 UTC Mon Jan 1 2030\n description Building configuration...\n x Current configuration : 100 bytes\nCurrent configuration : 100 bytes in total\nntp clock-period 17179869 extra\nntp clock-period\nUsing 5 of 10 bytes\nUsing 5 out of 10 byte\n! NVRAM config last updatedat noon\n! Last configuration change at 12:34 UTC Mon Jan 1 2030\n! Last configuration change at 12:34:56 UTC Mon Jan 1 30 by admin\nBuilding configuration... done\nend\n! Last configuration change at 12:34:56 UTC Mon Jan  1 2030 by admin";

	private const string XR_1 = "Mon Jan  1 12:34:56.789 UTC\nBuilding configuration...\n!! IOS XR Configuration 7.3.2\n!! Last configuration change at 12:34:56 UTC Mon Jan 01 2030 by admin\n!\nhostname xr1\ninterface MgmtEth0/RP0/CPU0/0\n ipv4 address 192.0.2.10 255.255.255.0\n!\nend";

	private const string XR_2 = "  TUE feb 7 01:02:03 PST  \n  !! last configuration change AT 01:02:03 PST Wed February 07 2029 by Op_1\nbuilding CONFIGURATION...\nhostname xr2\nMon Jan  1 12:34:56 UTC\nend";

	private const string XR_3 = "hostname xr1\n!! Last configuration change at 12:34:56 UTC Mon Jan 1 2030 by admin\n!!Last configuration change at 12:34:56 UTC Mon Jan 01 2030 by admin\n!! Last configuration change at 12:34:56 UTC Mon Jan 01 2030\nMon Jan  1 12:34:56 UTC extra words\nMon Jan  1 12:34 UTC\nMon Foo  1 12:34:56 UTC\n description Mon Jan  1 12:34:56 UTC\nBuilding configuration...\n!! Last configuration change at 12:34:56 UTC Mon Jan 01 2030 by admin\nend";

	private const string NX_1 = "!Command: show running-config\n!Running configuration last done at: Mon Jan  1 12:34:56 2030\n!Time: Mon Jan  1 12:34:57 2030\n\nversion 9.3(5) Bios:version\nhostname n9k\n!\n!Startup config saved at: Mon Jan  1 12:30:00 2030\ninterface mgmt0\n  ip address 192.0.2.20/24\nend";

	private const string NX_2 = "  !COMMAND: show running-config all\n!time: Tue Feb 29 01:02:03 2028\n  !RUNNING CONFIGURATION LAST DONE AT: x\n!startup CONFIG saved AT: y\nhostname n9k-2\nend";

	private const string NX_3 = "hostname n9k\n! Command: show running-config\n!Commands: none\n x !Time: Mon Jan  1 12:34:57 2030\n!Timer: 5\n!Running configuration last done at x\n!Startup config saved at x\n description !Command: x\n!Time: Mon Jan  1 12:34:57 2030\nend";

	private const string ASA_1 = ": Saved\n: Written by enable_15 at 12:34:56.789 UTC Mon Jan 1 2030\n!\nASA Version 9.12(4)\nhostname fw1\n!\ninterface GigabitEthernet0/0\n nameif outside\n security-level 0\n!\nCryptochecksum:0123456789abcdef0123456789abcdef\nend";

	private const string ASA_2 = "  : SAVED  \n: WRITTEN BY enable_15 AT 01:02:03.456 PST Tue Feb 29 2028\nhostname fw2\n  CRYPTOCHECKSUM:0123456789ABCDEF  \nend";

	private const string ASA_3 = "hostname fw1\n: Saved by admin\n:Saved\n: Written\n: Writtenby admin\nCryptochecksum: 0123456789abcdef\nCryptochecksum:xyz\nCryptochecksum:0123456789abcdef extra\n x : Saved\n description Cryptochecksum:abcdef\nCryptochecksum:abcdef\nend";

	private const string MIXED = "Building configuration...\r\nCurrent configuration : 1 bytes\r\n!Command: show running-config\r\n!! Last configuration change at 12:34:56 UTC Mon Jan 01 2030 by admin\r\n: Saved\r\n! Last configuration change at 12:34:56 UTC Mon Jan  1 2030 by admin\r\nCryptochecksum:0123456789abcdef\r\n!Time: Mon Jan  1 12:34:57 2030\r\nMon Jan  1 12:34:56.789 UTC\r\nntp clock-period 5\r\nhostname mixed\r\n! Time: Mon Jan  1 12:34:57 2030\r\nend";

	private const string ONLY_ALL = "Building configuration...\nCurrent configuration : 1 bytes\nUsing 1 out of 2 bytes\n! Last configuration change at 12:34:56 UTC Mon Jan  1 2030 by admin\n!! Last configuration change at 12:34:56 UTC Mon Jan 01 2030 by admin\n! NVRAM config last updated at x\nntp clock-period 5\nMon Jan  1 12:34:56.789 UTC\n!Command: show running-config\n!Time: Mon Jan  1 12:34:57 2030\n!Running configuration last done at: x\n!Startup config saved at: y\n: Saved\n: Written by enable_15 at 12:34:56.789 UTC Mon Jan 1 2030\nCryptochecksum:0123456789abcdef";

	private const string IOS_1_IOS_ALL = "57C811F5DA2F912B0201DF53887A8E6E0E2A3E8D9629CC1850D08063FDCC5B65";

	private const string IOS_1_XR = "F50F02DADA1D06ACC97529B87B644E3E53BBD649682CF4849D7C61FB1DF590A0";

	private const string IOS_1_NXOS_ASA_EOS_NONE_WITHOUT = "34A5C626196469333F5A9D80991C186C9DB307F548C9DFD90877DFBAF6DB3F27";

	private const string IOS_2_IOS_ALL = "C5F636E4163A03FC040187EBBCFEB95A01A01A4E37D57445A101A79B5714A3F9";

	private const string IOS_2_XR = "9011DF5FEEC258A6F362305801B223EDED90B0947792626322E724992DDA1D17";

	private const string IOS_2_NXOS_ASA_EOS_NONE_WITHOUT = "C41AF7A0F4C41B660C641B764690B908052B761E160AB0054DBD1947E15FF591";

	private const string IOS_3_IOS_ALL = "A8EEE8A04F97091EE12411C7A08CD682A4D36CA92AB479D00128E2A667412F99";

	private const string IOS_3_XR_NXOS_ASA_EOS_NONE_WITHOUT = "B3B65D8860F17C18DC9073D82E47E97C1F162BB0322D3F63ADF3B579A9125CED";

	private const string XR_1_IOS = "39A6F9D8676699330258C8CDFC9797D47CC1E7E49A602D0C76588EEA45A821CF";

	private const string XR_1_XR_ALL = "19C7AC6533FEC14B9169B8D58850BF17092D0647ABD3B1649A1236144D3D5F23";

	private const string XR_1_NXOS_ASA_EOS_NONE_WITHOUT = "FA222CB05B6D6C67F71419F933CB930249FDA29F885787D1F409E26EC01DA212";

	private const string XR_2_IOS = "0BF42B89F4154BE3F4FA5781F8607459CDCF9C84BF6DCD57BD82E21FBACBC4AA";

	private const string XR_2_XR_ALL = "AEA3C5B99B037EB86398F7931977765348B401577663650CFC9321C6E2E76CF3";

	private const string XR_2_NXOS_ASA_EOS_NONE_WITHOUT = "F044E55C4BF1DCCBA71AE0FAC043CA5A67AFEC6F7C30B781D6B674008486B403";

	private const string XR_3_IOS = "D6DB8AB9E08BF5370068F9182FE0E2424710FF0FF55B6C1A44F3472EFAB72E03";

	private const string XR_3_XR_ALL = "7F1DA0B2E3DFE31646DB3CF8FCDB3267800684BB856A0634E1C6CA0BD8FDBA51";

	private const string XR_3_NXOS_ASA_EOS_NONE_WITHOUT = "0B77ADFCA3802EA5E6EB60606944EAD4A47B5483F1F6A61B83B383137C6BAE79";

	private const string NX_1_IOS_XR_ASA_NONE = "62504CE51A88732FE47713E929FAAD5F6426FEC61BCCB98C16E466393B48122B";

	private const string NX_1_NXOS_ALL = "F509A117349A85A570B03589DFA0C06FA2A0FA77AC66379332C46638CDB770BE";

	private const string NX_1_EOS = "A9008C47E69802EE85ABA6EC6501558C4F7E6A7B51B820DEC090530792CBBA21";

	private const string NX_2_IOS_XR_ASA_NONE = "C2969EC25041A1CDC224EB9FBB78E0FC29CE9549219E32E2BD7D96AF91528F2C";

	private const string NX_2_NXOS_ALL = "F0B41ED2A6B29D83B6E02A8EDB8B2566CE95D30C63530A017EABE1B0125311D6";

	private const string NX_2_EOS = "5D8E2FBFE2E1D5D30E8D8151E2DFD3803B6D52DA277D590DD43DE76973CADE3C";

	private const string NX_3_IOS_XR_ASA_NONE = "B2A412DF4AFAB02F9332526332D3A2D1258F32FC4D4D12628971B68DE505F56E";

	private const string NX_3_NXOS = "B4C329D0D4E75C33AC6CF5472E1B17045594F10BBFD0F6BDE0513CD0833F2FB5";

	private const string NX_3_ALL_EOS = "6A48A68204556CE31294ECF032C7D341927D5ECF667D70DE28AE29150F47EA7E";

	private const string ASA_1_IOS_XR_NXOS_EOS_NONE_WITHOUT = "C94BFD6445C5AAAF6D7453D91B5BAE8DA122F478B0813D0A4B5E8194ABE6F8AC";

	private const string ASA_1_ASA_ALL = "87A11FF0A3D5A045AB7E9165013FF4112E8851AE0D3DEB5E4DD2EE7FEBF6E649";

	private const string ASA_2_IOS_XR_NXOS_EOS_NONE_WITHOUT = "5C46560D54B641D744DAC766D9D7EFC48796BE63FF25CD32973BD3E1CBBCF754";

	private const string ASA_2_ASA_ALL = "E80C13110335A3D79CACEEF454B444940CE43F1931853720A2E19EEFADEF35D9";

	private const string ASA_3_IOS_XR_NXOS_EOS_NONE_WITHOUT = "21E6E65F249ECAE256C1747DEEC3341CCBF8F2FD992E173CA849158B9A72C964";

	private const string ASA_3_ASA_ALL = "8163C9DBAD0CBDA752371801174CBECFA777D58E306E8E1556B3A40DEE2CE1F2";

	private const string MIXED_IOS = "D5AFF7F4AD2D873F46D88B7C6CDA9F75DD03419D1DA6B2DF2952AE37DFF7A124";

	private const string MIXED_XR = "A2C7D603F2BAC1F554BF01A376DAC3D28CA44F0973016E8EFC6E61DE3AF11E86";

	private const string MIXED_NXOS = "4E5731FF758E3904E49AE6C7A5757E52AE3EAC134A68F8B6089F699D91C0D49C";

	private const string MIXED_ASA = "6CFB2A96991CC7355A5BDA6F066389F51F1E71C239C2532D3A99E9CC91E80C1F";

	private const string MIXED_ALL = "CC6E79242C4EC1D23E6E5EA7CD07BA9386D928F77E792DC3BC385BAF1B0CC30B";

	private const string MIXED_EOS = "B862EC9910CC97164CE984356A3EE9052E46C22AA9A5516003DE0A2B3E772A0D";

	private const string MIXED_NONE = "D4C45D51B5F5C0B1FBEBFAEE4C44DCD668DA7FFA19A22D2F3C86B245357A9F78";

	private const string ONLY_ALL_IOS = "8DF17786E3F15CE9BA03AC76A85C03BEF3178BEF30BAD27582756940E7A2D9BB";

	private const string ONLY_ALL_XR = "FA961D60FB46B5D24F917CE8CCB49E510014E2F55B40F6FF13634544CA59E048";

	private const string ONLY_ALL_NXOS = "FC202828370B3BE56E2DAAA056EC731E58B8D54C510C1C7C23239212747555E5";

	private const string ONLY_ALL_ASA = "1397CC6194B7F16516868213DC7B4DBEA615E941730CDE8E0AD8939EFC185324";

	private const string ONLY_ALL_ALL = "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855";

	private const string ONLY_ALL_EOS = "0F5B29A0546965E7AB26F69C4B69CD2EC887DDCB9C1AD8A59969FDA453292D8C";

	private const string ONLY_ALL_NONE = "3FA3BB7A890BB83ADF391E9F69445E826CD66AE8A6295F643EF3A72C6E7F768D";

	private static readonly Lazy<ConfigNormalizer> _ciscoLinuxAndAristaDrivers = new(BuildWithTheCiscoLinuxAndAristaDrivers);

	private static readonly Lazy<ConfigNormalizer> _bareContainer = new(BuildBareContainer);

	private static ConfigNormalizer BuildWithTheCiscoLinuxAndAristaDrivers()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver().AddAristaDriver().AddCiscoDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static ConfigNormalizer BuildBareContainer()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	/// <summary>
	/// Verifies the hash of each text under each device type against the literal that the code before the move produced, with the Cisco drivers in the host: the Cisco device types drop the lines of their family, the ones that apply every family drop the lines of all of
	/// them, and the device types of EOS and Linux keep what their own families keep. The container that adds the Cisco, Linux and Arista drivers and the container that adds every driver of the umbrella give the same hash.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="ios">The hash for the device types of the IOS family.</param>
	/// <param name="iosXr">The hash for the device type of the IOS XR family.</param>
	/// <param name="nxos">The hash for the device type of the NX-OS family.</param>
	/// <param name="asa">The hash for the device types of the ASA family.</param>
	/// <param name="every">The hash for the device types that apply every family.</param>
	/// <param name="eos">The hash for the device type of the EOS family.</param>
	/// <param name="none">The hash for the device type that has no patterns of its own.</param>
	[Theory]
	[InlineData(IOS_1, IOS_1_IOS_ALL, IOS_1_XR, IOS_1_NXOS_ASA_EOS_NONE_WITHOUT, IOS_1_NXOS_ASA_EOS_NONE_WITHOUT, IOS_1_IOS_ALL, IOS_1_NXOS_ASA_EOS_NONE_WITHOUT, IOS_1_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(IOS_2, IOS_2_IOS_ALL, IOS_2_XR, IOS_2_NXOS_ASA_EOS_NONE_WITHOUT, IOS_2_NXOS_ASA_EOS_NONE_WITHOUT, IOS_2_IOS_ALL, IOS_2_NXOS_ASA_EOS_NONE_WITHOUT, IOS_2_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(IOS_3, IOS_3_IOS_ALL, IOS_3_XR_NXOS_ASA_EOS_NONE_WITHOUT, IOS_3_XR_NXOS_ASA_EOS_NONE_WITHOUT, IOS_3_XR_NXOS_ASA_EOS_NONE_WITHOUT, IOS_3_IOS_ALL, IOS_3_XR_NXOS_ASA_EOS_NONE_WITHOUT, IOS_3_XR_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(XR_1, XR_1_IOS, XR_1_XR_ALL, XR_1_NXOS_ASA_EOS_NONE_WITHOUT, XR_1_NXOS_ASA_EOS_NONE_WITHOUT, XR_1_XR_ALL, XR_1_NXOS_ASA_EOS_NONE_WITHOUT, XR_1_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(XR_2, XR_2_IOS, XR_2_XR_ALL, XR_2_NXOS_ASA_EOS_NONE_WITHOUT, XR_2_NXOS_ASA_EOS_NONE_WITHOUT, XR_2_XR_ALL, XR_2_NXOS_ASA_EOS_NONE_WITHOUT, XR_2_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(XR_3, XR_3_IOS, XR_3_XR_ALL, XR_3_NXOS_ASA_EOS_NONE_WITHOUT, XR_3_NXOS_ASA_EOS_NONE_WITHOUT, XR_3_XR_ALL, XR_3_NXOS_ASA_EOS_NONE_WITHOUT, XR_3_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(NX_1, NX_1_IOS_XR_ASA_NONE, NX_1_IOS_XR_ASA_NONE, NX_1_NXOS_ALL, NX_1_IOS_XR_ASA_NONE, NX_1_NXOS_ALL, NX_1_EOS, NX_1_IOS_XR_ASA_NONE)]
	[InlineData(NX_2, NX_2_IOS_XR_ASA_NONE, NX_2_IOS_XR_ASA_NONE, NX_2_NXOS_ALL, NX_2_IOS_XR_ASA_NONE, NX_2_NXOS_ALL, NX_2_EOS, NX_2_IOS_XR_ASA_NONE)]
	[InlineData(NX_3, NX_3_IOS_XR_ASA_NONE, NX_3_IOS_XR_ASA_NONE, NX_3_NXOS, NX_3_IOS_XR_ASA_NONE, NX_3_ALL_EOS, NX_3_ALL_EOS, NX_3_IOS_XR_ASA_NONE)]
	[InlineData(ASA_1, ASA_1_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_1_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_1_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_1_ASA_ALL, ASA_1_ASA_ALL, ASA_1_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_1_IOS_XR_NXOS_EOS_NONE_WITHOUT)]
	[InlineData(ASA_2, ASA_2_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_2_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_2_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_2_ASA_ALL, ASA_2_ASA_ALL, ASA_2_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_2_IOS_XR_NXOS_EOS_NONE_WITHOUT)]
	[InlineData(ASA_3, ASA_3_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_3_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_3_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_3_ASA_ALL, ASA_3_ASA_ALL, ASA_3_IOS_XR_NXOS_EOS_NONE_WITHOUT, ASA_3_IOS_XR_NXOS_EOS_NONE_WITHOUT)]
	[InlineData(MIXED, MIXED_IOS, MIXED_XR, MIXED_NXOS, MIXED_ASA, MIXED_ALL, MIXED_EOS, MIXED_NONE)]
	[InlineData(ONLY_ALL, ONLY_ALL_IOS, ONLY_ALL_XR, ONLY_ALL_NXOS, ONLY_ALL_ASA, ONLY_ALL_ALL, ONLY_ALL_EOS, ONLY_ALL_NONE)]
	public void ComputeNormalized_WithTheCiscoDrivers_IsTheHashOfTheTreeBeforeTheMove(string text, string ios, string iosXr, string nxos, string asa, string every, string eos, string none)
	{
		// Arrange
		(string? DeviceType, string Expected)[] cases =
		[
			("cisco_ios", ios),
			("CISCO_IOS", ios),
			("cisco_xe", ios),
			("cisco_ioswlc", ios),
			("cisco_ios_lab", ios),
			("cisco_iosxr", ios),
			("cisco_xr", iosXr),
			("cisco_nxos", nxos),
			("cisco_asa", asa),
			("cisco_ftd", asa),
			(" cisco_asa ", asa),
			("something_new", every),
			(null, every),
			("arista_eos", eos),
			("linux", none),
		];
		(string Name, ConfigNormalizer Normalizer)[] hosts = [("cisco, linux and arista drivers", _ciscoLinuxAndAristaDrivers.Value), ("umbrella", HostNormalizer.Instance)];

		// Act
		string[] wrong = [.. hosts.SelectMany(host => cases.Where(row => ConfigHash.ComputeNormalized(text, row.DeviceType, host.Normalizer) != row.Expected).Select(row => $"{host.Name}: {row.DeviceType ?? "<null>"}"))];

		// Assert
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies the hash of each text without the Cisco drivers, on a normalizer made with the public constructor and on the normalizer of a container that holds no vendor driver: every Cisco device type, an unknown one and an absent one apply every family, so the
	/// Cisco lines are kept and the patterns of EOS and the common ones are applied, and the device types of EOS and Linux keep the hash they have with the drivers.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The hash for every device type: with no vendor driver in the host every device type applies only the patterns every platform shares.</param>
	[Theory]
	[InlineData(IOS_1, IOS_1_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(IOS_2, IOS_2_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(IOS_3, IOS_3_XR_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(XR_1, XR_1_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(XR_2, XR_2_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(XR_3, XR_3_NXOS_ASA_EOS_NONE_WITHOUT)]
	[InlineData(NX_1, NX_1_IOS_XR_ASA_NONE)]
	[InlineData(NX_2, NX_2_IOS_XR_ASA_NONE)]
	[InlineData(NX_3, NX_3_IOS_XR_ASA_NONE)]
	[InlineData(ASA_1, ASA_1_IOS_XR_NXOS_EOS_NONE_WITHOUT)]
	[InlineData(ASA_2, ASA_2_IOS_XR_NXOS_EOS_NONE_WITHOUT)]
	[InlineData(ASA_3, ASA_3_IOS_XR_NXOS_EOS_NONE_WITHOUT)]
	[InlineData(MIXED, MIXED_NONE)]
	[InlineData(ONLY_ALL, ONLY_ALL_NONE)]
	public void ComputeNormalized_WithoutTheCiscoDrivers_KeepsTheCiscoLinesAndAppliesOnlyTheSharedPatterns(string text, string expected)
	{
		// Arrange
		(string? DeviceType, string Expected)[] cases =
		[
			("cisco_ios", expected),
			("CISCO_IOS", expected),
			("cisco_xe", expected),
			("cisco_ioswlc", expected),
			("cisco_ios_lab", expected),
			("cisco_iosxr", expected),
			("cisco_xr", expected),
			("cisco_nxos", expected),
			("cisco_asa", expected),
			("cisco_ftd", expected),
			(" cisco_asa ", expected),
			("something_new", expected),
			(null, expected),
			("arista_eos", expected),
			("linux", expected),
		];
		(string Name, ConfigNormalizer Normalizer)[] hosts = [("public constructor", new ConfigNormalizer()), ("bare container", _bareContainer.Value)];

		// Act
		string[] wrong = [.. hosts.SelectMany(host => cases.Where(row => ConfigHash.ComputeNormalized(text, row.DeviceType, host.Normalizer) != row.Expected).Select(row => $"{host.Name}: {row.DeviceType ?? "<null>"}"))];

		// Assert
		Assert.Empty(wrong);
	}
}
