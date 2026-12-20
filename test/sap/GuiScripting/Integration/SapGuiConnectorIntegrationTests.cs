// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Integration;

/// <summary>
/// Integration tests of the connector against a running SAP Logon. They skip when SAP GUI is not running or scripting is disabled.
/// </summary>
/// <remarks>
/// <para>
/// Run them on a machine where SAP GUI for Windows 8.00 or 8.10 is running with scripting enabled: <c>dotnet test --filter-trait "Category=SapGui"</c>. They attach and
/// read; they never log on, open a connection, or change data.
/// </para>
/// </remarks>
[Trait("Category", "SapGui")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiConnectorIntegrationTests
{
	private const string NOT_RUNNING = "SAP GUI is not running, or scripting is disabled.";

	/// <summary>
	/// Verifies that the connector attaches to the running SAP Logon and reports a release inside the supported range.
	/// </summary>
	[Fact]
	public void Connect_AttachesToTheRunningSapLogon()
	{
		// Arrange
		using SapGuiLiveEnvironment? live = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(live is not null, NOT_RUNNING);

		// Act
		ISapGuiApplication application = live.Application;

		// Assert
		Assert.True(new SapGuiVersionRange(new SapGuiVersion(7, 40), new SapGuiVersion(8, 10)).Contains(application.Version), $"Unexpected SAP GUI release {application.Version}.");
		Assert.NotNull(application.Capabilities);
		Assert.NotNull(application.Connections);
	}

	/// <summary>
	/// Verifies that a supported range that excludes the installed release is refused with the release in the exception.
	/// </summary>
	[Fact]
	public void Connect_ReleaseOutsideTheConfiguredRange_ThrowsUnsupportedVersion()
	{
		// Arrange
		using SapGuiLiveEnvironment? live = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(live is not null, NOT_RUNNING);
		SapGuiVersion installed = live.Application.Version;
		SapGuiVersion other = installed >= new SapGuiVersion(8, 10) ? new SapGuiVersion(8, 0) : new SapGuiVersion(8, 10);

		// Act
		UnsupportedSapGuiVersionException exception = Assert.Throws<UnsupportedSapGuiVersionException>(() => SapGuiLiveEnvironment.TryAttach(options => options.SupportedVersions = new SapGuiVersionRange(other, other)));

		// Assert
		Assert.Equal(installed, exception.Version);
	}

	/// <summary>
	/// Verifies that two attaches are independent: disposing one leaves the other usable.
	/// </summary>
	[Fact]
	public void Connect_Twice_DisposingOneLeavesTheOtherUsable()
	{
		// Arrange
		using SapGuiLiveEnvironment? first = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(first is not null, NOT_RUNNING);
		using SapGuiLiveEnvironment? second = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(second is not null, NOT_RUNNING);

		// Act
		first.Dispose();

		// Assert
		Assert.NotNull(second.Application.Connections);
	}

	/// <summary>
	/// Verifies that the connector works from the dedicated STA thread of the dispatcher.
	/// </summary>
	[Fact]
	public async Task Connect_OnTheStaDispatcherThread_Works()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSapGuiScripting();
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISapGuiConnector connector = provider.GetRequiredService<ISapGuiConnector>();
		ISapGuiStaDispatcher dispatcher = provider.GetRequiredService<ISapGuiStaDispatcher>();

		// Act
		SapGuiVersion? version = await dispatcher.InvokeAsync(
			() =>
			{
				try
				{
					using ISapGuiApplication application = connector.Connect();
					return (SapGuiVersion?)application.Version;
				}
				catch (SapGuiScriptingUnavailableException)
				{
					return null;
				}
			},
			TestContext.Current.CancellationToken);

		// Assert
		Assert.SkipUnless(version is not null, NOT_RUNNING);
		Assert.True(version.Value >= new SapGuiVersion(7, 40));
	}
}
