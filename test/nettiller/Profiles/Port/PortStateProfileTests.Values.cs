// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Profiles.Port.PortProfileSamples;

namespace GoldBull.NetTiller.Profiles.Port;

public sealed partial class PortStateProfileTests
{
	/// <summary>
	/// Verifies that rendering replaces every occurrence of the placeholder with the interface name and nothing else.
	/// </summary>
	/// <param name="template">The command template.</param>
	/// <param name="interfaceName">The name of the interface.</param>
	/// <param name="expected">The rendered command.</param>
	[Theory]
	[InlineData("show interfaces {interface}", "GigabitEthernet0/1", "show interfaces GigabitEthernet0/1")]
	[InlineData("show logging | include {interface}", "Eth1/1", "show logging | include Eth1/1")]
	[InlineData("{interface} and {interface}", "eth1", "eth1 and eth1")]
	[InlineData("shutdown", "eth1", "shutdown")]
	[InlineData("set / interface {interface} admin-state disable", "ethernet-1/1", "set / interface ethernet-1/1 admin-state disable")]
	[InlineData("show {Interface} {other}", "eth1", "show {Interface} {other}")]
	[InlineData("", "eth1", "")]
	public void Render_ReplacesEveryPlaceholder(string template, string interfaceName, string expected)
	{
		// Act
		string rendered = PortStateProfile.Render(template, interfaceName);

		// Assert
		Assert.Equal(expected, rendered);
	}

	/// <summary>
	/// Verifies that the interface name goes in as it is: text that looks like the placeholder or like a replacement pattern is neither expanded nor rendered again.
	/// </summary>
	/// <param name="interfaceName">The name of the interface.</param>
	[Theory]
	[InlineData("{interface}")]
	[InlineData("a$1b")]
	[InlineData("$&")]
	[InlineData("x{interface}y{interface}")]
	public void Render_InsertsTheNameVerbatim(string interfaceName)
	{
		// Act
		string rendered = PortStateProfile.Render("show interfaces {interface} detail", interfaceName);

		// Assert
		Assert.Equal("show interfaces " + interfaceName + " detail", rendered);
	}

	/// <summary>
	/// Verifies that rendering refuses a template or a name that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void Render_WithNullArguments_Throws()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>("template", () => PortStateProfile.Render(null!, "eth1"));
		Assert.Throws<ArgumentNullException>("interfaceName", () => PortStateProfile.Render(STATUS, null!));
	}

	/// <summary>
	/// Verifies which device types a profile applies to: all of them, except the listed ones, whatever the letter case and the white space around it; no suffix is cut, so a name that carries one is another device type.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expected">Whether the profile applies.</param>
	[Theory]
	[InlineData("cisco_ioswlc", false)]
	[InlineData("CISCO_IOSWLC", false)]
	[InlineData("  cisco_ioswlc\t", false)]
	[InlineData("cisco_ios", true)]
	[InlineData("cisco_xe", true)]
	[InlineData("cisco_ioswlc_serial", true)]
	[InlineData("cisco_ioswlc_ssh", true)]
	[InlineData("", true)]
	public void AppliesTo_ExcludesTheListedDeviceTypes(string deviceType, bool expected)
	{
		// Arrange
		PortStateProfile profile = Valid() with { ExceptDeviceTypes = ["cisco_ioswlc"] };

		// Act
		bool applies = profile.AppliesTo(deviceType);

		// Assert
		Assert.Equal(expected, applies);
	}

	/// <summary>
	/// Verifies that a profile which excludes nothing applies to every device type.
	/// </summary>
	[Fact]
	public void AppliesTo_WithNoExclusion_AppliesToEveryDeviceType()
	{
		// Arrange
		PortStateProfile profile = Valid();

		// Act & Assert
		Assert.True(profile.AppliesTo("cisco_ioswlc"));
		Assert.True(profile.AppliesTo("anything"));
	}

	/// <summary>
	/// Verifies that a list assigned to a member is copied, so the creator cannot change a profile through the list it kept.
	/// </summary>
	[Fact]
	public void Collections_AreCopiedWhenAssigned()
	{
		// Arrange
		List<string> diagnostics = [STATUS];
		List<string> except = ["cisco_ioswlc"];
		List<string> shutdown = ["interface {interface}", "shutdown"];
		List<string> noShutdown = ["interface {interface}", "no shutdown"];
		List<string> adminDown = ["is administratively down"];
		List<string> operUp = ["line protocol is up"];
		List<string> operDown = ["line protocol is down"];
		List<string> errDisabled = ["err-disabled"];
		List<string> notFound = ["Invalid interface"];
		List<string> management = [@"^mgmt0$"];

		// Act
		PortStateProfile profile = new()
		{
			StatusCommand = STATUS,
			DiagnosticCommands = diagnostics,
			ShutdownCommands = shutdown,
			NoShutdownCommands = noShutdown,
			AdminDownPatterns = adminDown,
			OperUpPatterns = operUp,
			OperDownPatterns = operDown,
			ErrDisabledPatterns = errDisabled,
			NotFoundPatterns = notFound,
			ManagementInterfacePatterns = management,
			ExceptDeviceTypes = except,
		};
		diagnostics.Add("show version {interface}");
		except.Clear();
		shutdown.Clear();
		noShutdown.Clear();
		adminDown.Clear();
		operUp.Clear();
		operDown.Clear();
		errDisabled.Clear();
		notFound.Clear();
		management.Clear();

		// Assert
		Assert.Equal([STATUS], profile.DiagnosticCommands);
		Assert.Equal(["cisco_ioswlc"], profile.ExceptDeviceTypes);
		Assert.Equal(["interface {interface}", "shutdown"], profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "no shutdown"], profile.NoShutdownCommands);
		Assert.Equal(["is administratively down"], profile.AdminDownPatterns);
		Assert.Equal(["line protocol is up"], profile.OperUpPatterns);
		Assert.Equal(["line protocol is down"], profile.OperDownPatterns);
		Assert.Equal(["err-disabled"], profile.ErrDisabledPatterns);
		Assert.Equal(["Invalid interface"], profile.NotFoundPatterns);
		Assert.Equal([@"^mgmt0$"], profile.ManagementInterfacePatterns);
	}

	/// <summary>
	/// Verifies that the entries of the excluded device types are trimmed when they are assigned, like the aliases of a descriptor.
	/// </summary>
	[Fact]
	public void ExceptDeviceTypes_AreTrimmedWhenAssigned()
	{
		// Act
		PortStateProfile profile = Valid() with { ExceptDeviceTypes = ["  cisco_ioswlc\t", null!] };

		// Assert
		Assert.Equal(["cisco_ioswlc", string.Empty], profile.ExceptDeviceTypes);
	}

	/// <summary>
	/// Verifies that a <see langword="with"/> expression copies the profile and leaves the original untouched.
	/// </summary>
	[Fact]
	public void With_LeavesTheOriginalUnchanged()
	{
		// Arrange
		PortStateProfile original = Valid();

		// Act
		PortStateProfile changed = original with { RequiresExplicitAllow = !original.RequiresExplicitAllow, StatusCommand = "show interface {interface}" };

		// Assert
		Assert.Equal(STATUS, original.StatusCommand);
		Assert.NotEqual(original.RequiresExplicitAllow, changed.RequiresExplicitAllow);
		Assert.Same(original.DiagnosticCommands, changed.DiagnosticCommands);
	}
}
