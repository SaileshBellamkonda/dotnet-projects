// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using FrrVtyshCaptures = GoldBull.NetTiller.TestKit.TestDoubles.FrrVtyshCaptures;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Hermetic tests of the pieces of the PortDown simulation, so that a defect in the simulator is found here and not as a puzzling failure of a scenario: the in-memory interface
/// state, the vendor-name map, the configuration-line parser, the status renderers, and the consistency of the platform cases with the test classes that run them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortSimulationTests
{
	/// <summary>Verifies that a port which does not exist reads as missing.</summary>
	[Fact]
	public void Read_OfAMissingPort_IsMissing()
	{
		// Arrange
		InMemoryInterfaceState state = new();

		// Act & Assert
		Assert.Equal(InterfaceStatus.Missing, state.Read("eth9"));
	}

	/// <summary>Verifies that bringing a port up renegotiates the link under the default policy: the carrier fault is gone and the port is operationally up.</summary>
	[Fact]
	public void NoShutdown_ByDefault_ClearsAFaultTheBounceIsFor()
	{
		// Arrange
		InMemoryInterfaceState state = new InMemoryInterfaceState().AddPort("eth1");
		state.SetCarrier("eth1", present: false);
		Assert.Equal(new InterfaceStatus(true, true, false), state.Read("eth1"));

		// Act
		state.SetAdmin("eth1", adminUp: false);
		state.SetAdmin("eth1", adminUp: true);

		// Assert
		Assert.Equal(new InterfaceStatus(true, true, true), state.Read("eth1"));
		Assert.Equal(["eth1 down", "eth1 up"], state.AdminChanges);
	}

	/// <summary>Verifies the other policy: the fault outlives the bounce, so the port is administratively up and operationally down.</summary>
	[Fact]
	public void NoShutdown_WhenTheFaultOutlivesTheBounce_LeavesThePortDown()
	{
		// Arrange
		InMemoryInterfaceState state = new InMemoryInterfaceState().AddPort("eth1");
		state.NoShutdown = NoShutdownEffect.KeepsFault;
		state.SetCarrier("eth1", present: false);

		// Act
		state.SetAdmin("eth1", adminUp: false);
		state.SetAdmin("eth1", adminUp: true);

		// Assert
		Assert.Equal(new InterfaceStatus(true, true, false), state.Read("eth1"));
	}

	/// <summary>Verifies that the test thread can bring the carrier back (a recovery without action) and take it away again (a flap).</summary>
	[Fact]
	public void SetCarrier_TakesTheCarrierAwayAndGivesItBack()
	{
		// Arrange
		InMemoryInterfaceState state = new InMemoryInterfaceState().AddPort("eth1");

		// Act & Assert
		state.SetCarrier("eth1", present: false);
		Assert.False(state.Read("eth1").LowerUp);
		state.SetCarrier("eth1", present: true);
		Assert.True(state.Read("eth1").LowerUp);
		Assert.Empty(state.AdminChanges);
	}

	/// <summary>Verifies that downing one end of a link clears the carrier of the other end, like a veth pair, and that bringing it back restores it.</summary>
	[Fact]
	public void Link_DowningOneEnd_ClearsTheCarrierOfTheOther()
	{
		// Arrange
		InMemoryInterfaceState state = new InMemoryInterfaceState().AddPort("eth1").AddPort("eth2").Link("eth1", "eth2");
		Assert.True(state.Read("eth1").LowerUp);

		// Act & Assert
		state.SetAdmin("eth2", adminUp: false);
		Assert.Equal(new InterfaceStatus(true, true, false), state.Read("eth1"));
		Assert.Equal(new InterfaceStatus(true, false, false), state.Read("eth2"));
		state.SetAdmin("eth2", adminUp: true);
		Assert.True(state.Read("eth1").LowerUp);
	}

	/// <summary>Verifies that a port the platform shut down for a violation is operationally down and that a no-shutdown clears the state.</summary>
	[Fact]
	public void ErrDisabled_IsOperationallyDownAndClearedByTheBounce()
	{
		// Arrange
		InMemoryInterfaceState state = new InMemoryInterfaceState().AddPort("eth1");
		state.SetErrDisabled("eth1", errDisabled: true);
		Assert.Equal(new InterfaceStatus(true, true, false, true), state.Read("eth1"));

		// Act
		state.SetAdmin("eth1", adminUp: false);
		state.SetAdmin("eth1", adminUp: true);

		// Assert
		Assert.Equal(new InterfaceStatus(true, true, true), state.Read("eth1"));
	}

	/// <summary>Verifies that the log of changes lists real transitions only: a line that sets the state the port is already in changes nothing.</summary>
	[Fact]
	public void AdminChanges_ListOnlyTransitions()
	{
		// Arrange
		InMemoryInterfaceState state = new InMemoryInterfaceState().AddPort("eth1", adminUp: false);

		// Act
		state.SetAdmin("eth1", adminUp: false);
		state.SetAdmin("eth1", adminUp: true);
		state.SetAdmin("eth1", adminUp: true);

		// Assert
		Assert.Equal(["eth1 up"], state.AdminChanges);
	}

	/// <summary>Verifies that a vendor name resolves whatever its case, that the abbreviation and the full name give the same port, and that an unknown name does not resolve.</summary>
	[Fact]
	public void NameMap_ResolvesAbbreviationsWithoutRegardToCase()
	{
		// Arrange
		InterfaceNameMap names = new InterfaceNameMap().Add("eth1", "GigabitEthernet0/1", "Gi0/1");

		// Act & Assert
		Assert.True(names.TryResolve("gi0/1", out string linuxName, out string canonicalName));
		Assert.Equal("eth1", linuxName);
		Assert.Equal("GigabitEthernet0/1", canonicalName);
		Assert.True(names.TryResolve("GIGABITETHERNET0/1", out linuxName, out _));
		Assert.Equal("eth1", linuxName);
		Assert.False(names.TryResolve("Gi0/2", out _, out string unknown));
		Assert.Equal("Gi0/2", unknown);
	}

	/// <summary>Verifies that the parser understands the shapes of the configuration lines of the platforms.</summary>
	/// <param name="line">The line.</param>
	/// <param name="kind">What it means (a name of <c>PortConfigKind</c>).</param>
	/// <param name="name">The interface it names, if it names one.</param>
	[Theory]
	[InlineData("interface GigabitEthernet0/1", nameof(PortConfigKind.EntersInterface), "GigabitEthernet0/1")]
	[InlineData("shutdown", nameof(PortConfigKind.Shutdown), null)]
	[InlineData("no shutdown", nameof(PortConfigKind.NoShutdown), null)]
	[InlineData("undo shutdown", nameof(PortConfigKind.NoShutdown), null)]
	[InlineData("set interfaces ge-0/0/1 disable", nameof(PortConfigKind.Shutdown), "ge-0/0/1")]
	[InlineData("delete interfaces ge-0/0/1 disable", nameof(PortConfigKind.NoShutdown), "ge-0/0/1")]
	[InlineData("set interfaces ethernet eth1 disable", nameof(PortConfigKind.Shutdown), "eth1")]
	[InlineData("delete interfaces ethernet eth1 disable", nameof(PortConfigKind.NoShutdown), "eth1")]
	[InlineData("ip link set dev eth1 down", nameof(PortConfigKind.Shutdown), "eth1")]
	[InlineData("ip link set dev eth1 up", nameof(PortConfigKind.NoShutdown), "eth1")]
	[InlineData("set / interface ethernet-1/1 admin-state disable", nameof(PortConfigKind.Shutdown), "ethernet-1/1")]
	[InlineData("set / interface ethernet-1/1 admin-state enable", nameof(PortConfigKind.NoShutdown), "ethernet-1/1")]
	[InlineData("/interface disable ether2", nameof(PortConfigKind.Shutdown), "ether2")]
	[InlineData("/interface enable ether2", nameof(PortConfigKind.NoShutdown), "ether2")]
	[InlineData("/interface print terse without-paging where name=ether2", nameof(PortConfigKind.None), null)]
	[InlineData("set / system information location lab", nameof(PortConfigKind.None), null)]
	[InlineData("description uplink", nameof(PortConfigKind.None), null)]
	[InlineData("commit", nameof(PortConfigKind.None), null)]
	public void ConfigLine_Parse_UnderstandsThePlatformsSyntax(string line, string kind, string? name)
	{
		// Act
		PortConfigLine parsed = PortConfigLine.Parse(line);

		// Assert
		Assert.Equal(kind, parsed.Kind.ToString());
		Assert.Equal(name, parsed.Name);
	}

	/// <summary>Verifies that every platform renders its four states in four different texts that name the port, and a missing port in a text that does not.</summary>
	/// <param name="key">The platform.</param>
	[Theory]
	[MemberData(nameof(AllPlatforms))]
	public void StatusRenderer_RendersEveryStateInItsOwnWording(string key)
	{
		// Arrange
		PortPlatformCase platform = PortPlatformCase.For(key);
		string Render(InterfaceStatus status) => string.Join('\n', PortStatusRenderer.Status(platform.Dialect, platform.LongName, status));

		// Act
		string up = Render(new InterfaceStatus(true, true, true));
		string adminDown = Render(new InterfaceStatus(true, false, false));
		string operDown = Render(new InterfaceStatus(true, true, false));
		string errDisabled = Render(new InterfaceStatus(true, true, false, true));
		string missing = Render(InterfaceStatus.Missing);

		// Assert
		Assert.Contains(platform.LongName, up, StringComparison.Ordinal);
		Assert.NotEqual(up, missing);
		if (!platform.SupportsRemediation)
		{
			// PAN-OS and FortiOS always classify as unknown, so their text does not have to carry the state.
			return;
		}

		Assert.NotEqual(up, adminDown);
		Assert.NotEqual(up, operDown);
		Assert.NotEqual(adminDown, operDown);
		if (platform.HasErrDisabled)
		{
			Assert.NotEqual(operDown, errDisabled);
			Assert.NotEqual(adminDown, errDisabled);
		}

	}

	/// <summary>
	/// Verifies that the FRR renderer reproduces what a real vtysh printed for each state of the port: the text is the capture of <c>FrrVtyshCaptures</c> (the one the classifier tests of
	/// the <c>frr</c> profile use), with only the name substituted, so a scenario row classifies real text.
	/// </summary>
	[Fact]
	public void StatusRenderer_Frr_ReproducesTheCapturedText()
	{
		// Arrange
		static string Render(InterfaceStatus status) => string.Join('\n', PortStatusRenderer.Status(PortDialect.Frr, "eth1", status));

		// Act & Assert
		Assert.Equal(FrrVtyshCaptures.SHOW_INTERFACE_UP, Render(new InterfaceStatus(true, true, true)));
		Assert.Equal(FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN, Render(new InterfaceStatus(true, true, false)));
		Assert.Equal(FrrVtyshCaptures.SHOW_INTERFACE_ADMIN_DOWN, Render(new InterfaceStatus(true, false, false)));
		Assert.Equal(PortStatusRenderer.Status(PortDialect.Frr, "eth1", new InterfaceStatus(true, true, false)), PortStatusRenderer.Status(PortDialect.Frr, "eth1", new InterfaceStatus(true, true, false, true)));
		Assert.Equal(FrrVtyshCaptures.SHOW_INTERFACE_MISSING, string.Join('\n', PortStatusRenderer.NotFound(PortDialect.Frr, "eth9")));
		Assert.StartsWith("Interface eth0 is up, line protocol is down", PortStatusRenderer.Status(PortDialect.Frr, "eth0", new InterfaceStatus(true, true, false))[0], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the SR Linux renderer reproduces what a real SR Linux printed for each state of the port: the frame and the header lines of <c>NokiaSrlCaptures</c>, and for a port the
	/// device does not have the two rule lines with nothing between them.
	/// </summary>
	[Fact]
	public void StatusRenderer_NokiaSrl_ReproducesTheCapturedText()
	{
		// Arrange
		static string Render(string name, InterfaceStatus status) => string.Join('\n', PortStatusRenderer.Status(PortDialect.NokiaSrl, name, status));

		// Act & Assert
		Assert.Equal(NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowInterfaceUp), Render("ethernet-1/1", new InterfaceStatus(true, true, true)));
		Assert.Equal(NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowInterfacePeerDown), Render("ethernet-1/1", new InterfaceStatus(true, true, false)));
		Assert.Equal(NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowInterfaceAdminDown), Render("ethernet-1/9", new InterfaceStatus(true, false, false)));
		Assert.Equal(NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowInterfaceMissing), string.Join('\n', PortStatusRenderer.NotFound(PortDialect.NokiaSrl, "ethernet-1/99")));
		Assert.Equal(Render("ethernet-1/1", new InterfaceStatus(true, true, false)), Render("ethernet-1/1", new InterfaceStatus(true, true, false, true)));
	}

	/// <summary>
	/// Verifies that the RouterOS renderer reproduces what a real RouterOS 7.23.8 printed to the read of one interface for each state (running, disabled, not running), with the name of another port substituted, and
	/// that it prints nothing for an interface the device does not have. An err-disabled port reads as not running.
	/// </summary>
	[Fact]
	public void StatusRenderer_RouterOs_ReproducesTheCapturedLines()
	{
		// Arrange
		static string Render(string name, InterfaceStatus status) => string.Join('\n', PortStatusRenderer.Status(PortDialect.RouterOs, name, status));

		// Act & Assert
		Assert.Contains(Render("vlan-lab", new InterfaceStatus(true, true, true)), MikroTikCaptures.SizedInterfacePrintTerseWhereVlan, StringComparison.Ordinal);
		Assert.Contains(Render("vlan-lab", new InterfaceStatus(true, false, false)), MikroTikCaptures.SizedInterfacePrintTerseWhereVlanDisabled, StringComparison.Ordinal);
		Assert.Contains(Render("eoip-lab", new InterfaceStatus(true, true, false)), MikroTikCaptures.SizedInterfacePrintTerseWhereEoip, StringComparison.Ordinal);
		Assert.StartsWith("4 R name=ether2 type=vlan", Render("ether2", new InterfaceStatus(true, true, true)), StringComparison.Ordinal);
		Assert.Empty(PortStatusRenderer.NotFound(PortDialect.RouterOs, "ether99"));
		Assert.Equal(Render("ether2", new InterfaceStatus(true, true, false)), Render("ether2", new InterfaceStatus(true, true, false, true)));
	}

	/// <summary>
	/// Verifies how the log of a device tells the SR Linux wrapper from configuration: <c>enter candidate private</c> is the mode entry, <c>discard stay</c> and <c>enter running</c> are the
	/// wrapper that leaves it, <c>commit stay</c> is a commit, and only the <c>set</c> is configuration.
	/// </summary>
	[Fact]
	public void DeviceLog_TellsTheSrLinuxWrapperFromTheConfiguration()
	{
		// Arrange
		PortDeviceLog log = new();
		int session = log.StartSession();

		// Act
		log.Record(session, "enter candidate private", inConfig: false);
		log.Record(session, "set / interface ethernet-1/1 admin-state disable", inConfig: true);
		log.Record(session, "commit stay", inConfig: true);
		log.Record(session, "discard stay", inConfig: true);
		log.Record(session, "enter running", inConfig: true);

		// Assert
		Assert.Equal(["set / interface ethernet-1/1 admin-state disable"], log.ConfigLines);
		Assert.Equal(["enter candidate private"], log.ModeEntries);
		Assert.True(PortDeviceLog.IsCommit("commit stay"));
	}

	/// <summary>Verifies the shape of the cases: the templates take the interface, the status command is the first diagnostic, and a remediable platform has lines to shut an interface down and bring it up.</summary>
	/// <param name="key">The platform.</param>
	[Theory]
	[MemberData(nameof(AllPlatforms))]
	public void PlatformCase_IsWellFormed(string key)
	{
		// Arrange
		PortPlatformCase platform = PortPlatformCase.For(key);

		// Assert
		Assert.Contains("{0}", platform.StatusCommand, StringComparison.Ordinal);
		Assert.Equal(platform.StatusCommand, platform.DiagnosticCommands[0]);
		Assert.All(platform.DiagnosticCommands, static command => Assert.Contains("{0}", command, StringComparison.Ordinal));
		Assert.Equal(platform.SupportsRemediation, platform.ShutdownLines.Count > 0);
		Assert.Equal(platform.SupportsRemediation, platform.NoShutdownLines.Count > 0);
		Assert.Equal(platform.ShutdownLines.Count + platform.NoShutdownLines.Count, platform.Bounce(platform.LongName).Count);
		Assert.NotEqual(platform.LongName, platform.ProtectedName);
		Assert.NotEqual(platform.LongName, platform.MissingName);
		Assert.NotEqual(platform.LinuxName, platform.ProtectedLinuxName);
	}

	/// <summary>
	/// Verifies that every case is run: each device type of <see cref="PortPlatformCase.All"/> is named by the platforms of exactly one test class (or, for an alias, by the aliases of
	/// one), so a platform added to the matrix cannot be left without rows.
	/// </summary>
	[Fact]
	public void EveryPlatformCase_IsRunByExactlyOneTestClass()
	{
		// Arrange
		Dictionary<string, List<string>> platforms = [];
		Dictionary<string, List<string>> aliases = [];
		foreach (Type type in typeof(PortSimulationTests).Assembly.GetTypes().Where(static candidate => candidate.IsClass && !candidate.IsAbstract && candidate.Name.StartsWith("PortDownSimulated", StringComparison.Ordinal)))
		{
			Collect(type, "Platforms", platforms);
			Collect(type, "Aliases", aliases);
		}

		// Assert
		foreach (PortPlatformCase platform in PortPlatformCase.All)
		{
			Dictionary<string, List<string>> owners = platform.IsAlias ? aliases : platforms;
			Assert.True(owners.TryGetValue(platform.Key, out List<string>? classes) && classes.Count == 1, $"{platform.Key} is run by [{string.Join(", ", owners.GetValueOrDefault(platform.Key) ?? [])}]; expected exactly one test class.");
		}

		static void Collect(Type type, string property, Dictionary<string, List<string>> into)
		{
			PropertyInfo? member = type.GetProperty(property, BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
			if (member?.GetValue(null) is not IEnumerable<ITheoryDataRow> rows)
			{
				return;
			}

			foreach (ITheoryDataRow row in rows)
			{
				string key = (string)row.GetData()[0]!;
				if (!into.TryAdd(key, [type.Name]))
				{
					into[key].Add(type.Name);
				}
			}
		}
	}

	/// <summary>Gets the device type of every case, aliases included.</summary>
	public static TheoryData<string> AllPlatforms => PortPlatformCase.Keys(static _ => true);
}
