// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="DriversBuilderExtensions.UpdateEnterSequence"/>, the Enter sequence that the host chooses for a driver: that it replaces the one of the description, how it composes with an update of the driver, what it
/// records and reports, and that it is the layer below a connection and above the description when a session opens.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriversEnterSequenceTests
{
	private const string OWNER = DriverScopes.OWNER;

	private const string NOTHING_TO_UPDATE = "There was nothing to update, so this call changed nothing.";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the driver the registry creates carries the sequence of the host in the description of its terminal, that the other drivers keep theirs, and that the call is recorded as an update of the driver.
	/// </summary>
	[Fact]
	public void UpdateEnterSequence_ReplacesTheSequenceOfTheDescription_AndOnlyOfThatDriver()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os"))
			.Add(OWNER, DriverScopes.Definition("lab_os"))
			.UpdateEnterSequence("acme_os", "\r"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal("\r", DriverScopes.Read(registry, "acme_os").Terminal.EnterSequence);
		Assert.Equal("\r", registry.Resolve("acme_os").Platform.Terminal.EnterSequence);
		Assert.Equal("\n", DriverScopes.Read(registry, "lab_os").Terminal.EnterSequence);
		Assert.Equal("\n", DriverScopes.Read(registry, "generic").Terminal.EnterSequence);
		Assert.Contains(new FeatureRecord(FeatureSeams.DRIVER, "acme_os", FeatureAction.Updated, FeatureScope.Container, null, FeatureOwners.CORE), catalog.History);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a name stands for its characters, and that a later call replaces an earlier one.
	/// </summary>
	[Fact]
	public void UpdateEnterSequence_WithAName_StoresTheCharacters_AndALaterCallReplacesTheEarlierOne()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os"))
			.UpdateEnterSequence("acme_os", "crlf")
			.UpdateEnterSequence("acme_os", "LF")
			.Add(OWNER, DriverScopes.Definition("lab_os"))
			.UpdateEnterSequence("lab_os", "CRLF"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal("\n", DriverScopes.Read(registry, "acme_os").Terminal.EnterSequence);
		Assert.Equal("\r\n", DriverScopes.Read(registry, "lab_os").Terminal.EnterSequence);
	}

	/// <summary>
	/// Verifies that an update of the driver, which replaces its factory, keeps the sequence of the host, in either order of the two calls.
	/// </summary>
	/// <param name="setFirst">Whether the sequence is set before the update.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UpdateEnterSequence_ComposesWithAnUpdateOfTheDriver(bool setFirst)
	{
		// Arrange
		static IDriversBuilder Update(IDriversBuilder drivers) => drivers.Update(OWNER, "acme_os", static definition => definition with { Factory = static platform => new DescriptorDriver(platform) });
		ServiceCollection services = DriverScopes.Configure(drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
			_ = setFirst ? Update(drivers.UpdateEnterSequence("acme_os", "CR")) : Update(drivers).UpdateEnterSequence("acme_os", "CR");
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal("\r", DriverScopes.Read(registry, "acme_os").Terminal.EnterSequence);
	}

	/// <summary>
	/// Verifies that removing a driver removes the setting with it, so a driver added again has the sequence of its description.
	/// </summary>
	[Fact]
	public void UpdateEnterSequence_IsLostWhenTheDriverIsRemovedAndAddedAgain()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os"))
			.UpdateEnterSequence("acme_os", "CR")
			.RemoveDriver("acme_os")
			.Add(OWNER, DriverScopes.Definition("acme_os")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal("\n", DriverScopes.Read(registry, "acme_os").Terminal.EnterSequence);
	}

	/// <summary>
	/// Verifies that a driver that is not in the scope is a problem, as for an update, and that nothing else changes.
	/// </summary>
	[Fact]
	public void UpdateEnterSequence_OfAnAbsentDriver_IsAProblem()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.UpdateEnterSequence("nowhere_os", "CR"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "nowhere_os", null, FeatureSeverity.Problem, NOTHING_TO_UPDATE, FeatureOwners.CORE), Assert.Single(DriverScopes.Findings(services, FeatureSeams.DRIVER)));
		Assert.False(registry.IsSupported("nowhere_os"));
	}

	/// <summary>
	/// Verifies that a sequence that is not valid, or a blank device type, is refused at the call, before anything is changed.
	/// </summary>
	[Fact]
	public void UpdateEnterSequence_WithAnInvalidArgument_ThrowsAtTheCall()
	{
		// Arrange
		ServiceCollection services = new();

		// Act and assert
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(static drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
			_ = Assert.Throws<ArgumentException>(() => drivers.UpdateEnterSequence("acme_os", "x"));
			_ = Assert.Throws<ArgumentException>(() => drivers.UpdateEnterSequence("acme_os", string.Empty));
			_ = Assert.Throws<ArgumentException>(() => drivers.UpdateEnterSequence(" ", "CR"));
			_ = Assert.Throws<ArgumentException>(() => drivers.UpdateEnterSequence("acme_os", null!));
			_ = Assert.Throws<ArgumentNullException>(() => DriversBuilderExtensions.UpdateEnterSequence(null!, "acme_os", "CR"));
		});
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		Assert.Equal("\n", DriverScopes.Read(registry, "acme_os").Terminal.EnterSequence);
	}

	/// <summary>
	/// Verifies, on the line a session writes when it opens, that the sequence of the host replaces the one of the description, and that the sequence of the connection replaces both.
	/// </summary>
	/// <param name="connectionSequence">The sequence of the connection, or <see langword="null"/> for none.</param>
	/// <param name="expected">The characters the session writes.</param>
	[Theory]
	[InlineData(null, "\r")]
	[InlineData("\n", "\n")]
	[InlineData("\r\n", "\r\n")]
	public async Task Session_WritesTheSequenceOfTheHost_UnlessTheConnectionSetsOne(string? connectionSequence, string expected)
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")).UpdateEnterSequence("acme_os", "CR"));
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		await using ScriptedDeviceTransport transport = new(_time, "router#") { Responder = static _ => [new ScriptChunk("\r\nrouter#")] };
		transport.Emit("router#");
		DeviceConnectionOptions options = TestSessions.Options("acme_os", _time, verifyCommandEchoOverride: false, driverRegistry: registry, enterSequence: connectionSequence);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
		CommandResult result = await session.SendCommandAsync("show something", null, Ct);

		// Assert
		Assert.Equal(expected, transport.Writes[0]);
		Assert.Contains("show something" + expected, transport.Writes);
		Assert.Equal(expected, session.Context.EnterSequence);
		Assert.NotNull(result);
	}
}
