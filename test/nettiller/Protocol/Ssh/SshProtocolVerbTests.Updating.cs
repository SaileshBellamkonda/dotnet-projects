// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Telnet;

using Microsoft.Extensions.Configuration;

using static GoldBull.NetTiller.TestKit.Fixtures.ProtocolRegistrations;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class SshProtocolVerbTests
{
	#region Updating the options of the active protocol

	/// <summary>
	/// Verifies that updating the active SSH protocol applies the options after the ones before it, in the order of the calls, records the update, keeps the selection in force, and reports nothing.
	/// </summary>
	[Fact]
	public void UpdateSshProtocol_WhenSshIsActive_AppliesTheOptionsInOrder_AndRecordsUpdated()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options => options.MaxConcurrentChannels = 5);

		// Act
		INetTillerBuilder returned = builder.UpdateSshProtocol(static options => options.MaxConcurrentChannels = 8);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(8, provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue.MaxConcurrentChannels);
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER)], ProtocolRecords(provider));
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER), Record("ssh", FeatureAction.Updated, SSH_OWNER)], VerbHistory(provider));
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that updating SSH in a keyed domain changes the options of that domain only.
	/// </summary>
	[Fact]
	public void UpdateSshProtocol_InAKeyedDomain_ChangesTheOptionsOfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options => options.MaxConcurrentChannels = 2);
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB).UseSshProtocol(static options => options.MaxConcurrentChannels = 3);

		// Act
		_ = lab.UpdateSshProtocol(static options => options.MaxConcurrentChannels = 9);
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<SshOptions> monitor = provider.GetRequiredService<IOptionsMonitor<SshOptions>>();

		// Assert
		Assert.Equal(2, monitor.CurrentValue.MaxConcurrentChannels);
		Assert.Equal(9, monitor.Get(LAB).MaxConcurrentChannels);
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that updating SSH while another protocol is active, or before any protocol was selected, is a problem with fixed text, changes no option, and fails the options of NetTiller.
	/// </summary>
	/// <param name="telnetActive">Whether Telnet is the active protocol.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UpdateSshProtocol_WhenSshIsNotActive_IsAProblem_AndChangesNoOption(bool telnetActive)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (telnetActive)
		{
			_ = builder.UseTelnetProtocol();
		}

		bool ran = false;

		// Act
		_ = builder.UpdateSshProtocol(options =>
		{
			ran = true;
			options.MaxConcurrentChannels = 8;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.False(ran);
		Assert.Equal(new SshOptions().MaxConcurrentChannels, provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue.MaxConcurrentChannels);
		FeatureFinding problem = Assert.Single(ProtocolFindings(provider), static item => item.Severity == FeatureSeverity.Problem);
		Assert.Equal("ssh", problem.Key);
		Assert.Equal(SSH_OWNER, problem.Owner);
		Assert.Equal("There was nothing to update, so this call changed nothing.", problem.Text);
		Assert.DoesNotContain(CatalogOf(provider).History, static record => record.Action == FeatureAction.Updated);
		_ = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
	}

	#endregion
}
