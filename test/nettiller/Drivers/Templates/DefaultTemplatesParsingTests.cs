// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests that the verb that adds the default templates leaves packs on the scope that parse real output of the four Cisco platforms, and that the verbs that remove the Cisco packs leave no pack that serves them while the packs of the other vendor packages stay.
/// </summary>
/// <remarks>
/// <para>
/// The scope is one that keeps its packs by id (<see cref="StoringTemplatesBuilder"/>), so a removal changes what a platform is served by. The pack that serves the platform is found by the platforms that it lists, and its own catalog and templates parse the output, so the
/// check does not depend on a template engine. The platforms <c>cisco_xe</c> and <c>cisco_ioswlc</c> read the IOS pack through the template fallback of the IOS driver, which only an engine and the driver registry show together; that is tested where the engine is.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultTemplatesParsingTests
{
	/// <summary>Verifies that the packs added by the verb of the umbrella parse a real output of each Cisco platform into the fields of the template.</summary>
	/// <param name="platform">The Cisco platform.</param>
	/// <param name="command">The command that printed the output.</param>
	/// <param name="output">The output.</param>
	/// <param name="expected">The one record that the output holds, as <c>NAME=value</c> joined with semicolons.</param>
	[Theory]
	[InlineData("cisco_ios", "show clock", "*10:15:30.123 UTC Tue Nov 23 2026\n", "TIME=10:15:30.123;TIMEZONE=UTC;DAYWEEK=Tue;MONTH=Nov;DAY=23;YEAR=2026")]
	[InlineData("cisco_xr", "show ip interface brief", "GigabitEthernet0/0/0/0 10.0.0.1 Up Up default\n", "INTERFACE=GigabitEthernet0/0/0/0;IP_ADDRESS=10.0.0.1;STATUS=Up;PROTO=Up;VRF=default")]
	[InlineData("cisco_nxos", "show hostname", "nxos-spine-01\n", "HOSTNAME=nxos-spine-01")]
	[InlineData("cisco_asa", "show name", "name 10.1.1.1 inside-gw\n", "IP_ADDRESS=10.1.1.1;NAME=inside-gw")]
	public void AddDefaultTemplates_ParsesARealOutputOfEachCiscoPlatform(string platform, string command, string output, string expected)
	{
		// Act
		string[]? records = DefaultTemplatesParsing.Parse(static templates => templates.AddDefaultTemplates(), platform, command, output);

		// Assert
		Assert.NotNull(records);
		Assert.Equal([expected], records);
	}

	/// <summary>Verifies that the verb of the umbrella that adds the packs, followed by the verb that removes them, leaves no pack that serves a Cisco platform.</summary>
	/// <param name="platform">The Cisco platform.</param>
	/// <param name="command">The command that printed the output.</param>
	/// <param name="output">The output.</param>
	[Theory]
	[InlineData("cisco_ios", "show clock", "*10:15:30.123 UTC Tue Nov 23 2026\n")]
	[InlineData("cisco_xr", "show ip interface brief", "GigabitEthernet0/0/0/0 10.0.0.1 Up Up default\n")]
	[InlineData("cisco_nxos", "show hostname", "nxos-spine-01\n")]
	[InlineData("cisco_asa", "show name", "name 10.1.1.1 inside-gw\n")]
	public void RemoveDefaultTemplates_AfterAddDefaultTemplates_ServesNoCiscoPlatform(string platform, string command, string output)
	{
		// Act
		string[]? records = DefaultTemplatesParsing.Parse(static templates => templates.AddDefaultTemplates().RemoveDefaultTemplates(), platform, command, output);

		// Assert
		Assert.Null(records);
	}

	/// <summary>Verifies that removing the four Cisco packs from the scope that holds the default packs leaves exactly the packs of the seven other default vendor packages, in their order (the Cisco packs come last), and that a Cisco output is then not served.</summary>
	[Fact]
	public void RemoveCiscoTemplates_AfterAddDefaultTemplates_LeavesTheSevenOtherPacksAndServesNoCisco()
	{
		// Arrange
		StoringTemplatesBuilder scope = new();
		_ = scope.AddDefaultTemplates();

		// Act
		_ = scope.RemoveCiscoTemplates();

		// Assert
		Assert.Equal(["mikrotik-templates", "paloalto-templates", "juniper-templates", "fortinet-templates", "linux-templates", "vyos-templates", "arista-templates"], scope.Packs.Select(static pack => pack.Id));
		Assert.DoesNotContain(scope.Packs, static pack => pack.Platforms.Any(static platform => platform.StartsWith("cisco_", StringComparison.Ordinal)));
		Assert.Null(DefaultTemplatesParsing.Parse(static templates => templates.AddDefaultTemplates().RemoveCiscoTemplates(), "cisco_ios", "show clock", "*10:15:30.123 UTC Tue Nov 23 2026\n"));
	}

	/// <summary>Verifies that the verb that adds the IOS pack alone serves the platform <c>cisco_ios</c> and none of the other three Cisco platforms.</summary>
	[Fact]
	public void AddCiscoIosTemplates_Alone_ServesTheIosPlatformOnly()
	{
		// Act
		string[]? ios = DefaultTemplatesParsing.Parse(static templates => templates.AddCiscoIosTemplates(), "cisco_ios", "show clock", "*10:15:30.123 UTC Tue Nov 23 2026\n");
		string[]? xr = DefaultTemplatesParsing.Parse(static templates => templates.AddCiscoIosTemplates(), "cisco_xr", "show ip interface brief", "GigabitEthernet0/0/0/0 10.0.0.1 Up Up default\n");
		string[]? nxos = DefaultTemplatesParsing.Parse(static templates => templates.AddCiscoIosTemplates(), "cisco_nxos", "show hostname", "nxos-spine-01\n");
		string[]? asa = DefaultTemplatesParsing.Parse(static templates => templates.AddCiscoIosTemplates(), "cisco_asa", "show name", "name 10.1.1.1 inside-gw\n");

		// Assert
		Assert.NotNull(ios);
		Assert.Equal(["TIME=10:15:30.123;TIMEZONE=UTC;DAYWEEK=Tue;MONTH=Nov;DAY=23;YEAR=2026"], ios);
		Assert.Null(xr);
		Assert.Null(nxos);
		Assert.Null(asa);
	}
}
