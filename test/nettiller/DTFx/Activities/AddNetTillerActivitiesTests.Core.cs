// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

using LLL.DurableTask.Worker;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// The registrations of the activities next to the registrations of the Core client.
/// </summary>
public sealed partial class AddNetTillerActivitiesTests
{
	// The 25 device-type keys of the built-in drivers (the aliases included) and the alias the host added, in the order the registry lists them.
	private static readonly string[] _hostDeviceTypes =
	[
		"arista_eos",
		"brocade_vyos",
		"cisco_asa",
		"cisco_ios",
		"cisco_ioswlc",
		"cisco_nxos",
		"cisco_xe",
		"cisco_xr",
		"custom_commit_box",
		"endpoint_only",
		"fortinet",
		"frr",
		"generic",
		"generic_termserver",
		"huawei",
		"huawei_vrp",
		"huawei_vrpv8",
		"juniper",
		"juniper_junos",
		"linux",
		"mikrotik_routeros",
		"nokia_srl",
		"paloalto_panos",
		"terminal_server",
		"vyatta_vyos",
		"vyos",
	];

	/// <summary>
	/// Verifies that calling the registration twice adds no duplicate registrations.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_CalledTwice_AddsNoDuplicates()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		int afterFirst = services.Count;
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());

		// Assert: the worker infrastructure may register more than once, but nothing NetTiller related does.
		foreach (Type type in (Type[])[typeof(INetTillerClient), typeof(IDeviceSessionFactory), typeof(IDeviceLeaseCoordinator), typeof(DeviceDriverRegistry), typeof(NetTillerTelemetry), typeof(NetTillerActivityTelemetry)])
		{
			Assert.Equal(1, Count(services, type));
		}

		// The activities register no parser and no template provider: the host chooses a template engine or a parser.
		Assert.Equal(0, Count(services, typeof(ICliOutputParser)));
		Assert.Equal(0, Count(services, typeof(ITextExtractTemplateProvider)));

		foreach (Type activityInterface in _activityInterfaces)
		{
			Assert.Equal(1, Count(services, activityInterface));
		}

		Assert.True(afterFirst > 0);
	}

	/// <summary>
	/// Verifies that an earlier <c>AddNetTiller</c> call (with its own options) keeps its registrations, adds no duplicates, and that the activities use its client.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_AfterAddNetTiller_AddsNoDuplicatesAndSharesTheClient()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddNetTiller(o => AcceptAnyAt(o, "host-from-app"));
		int clientDescriptors = Count(services, typeof(INetTillerClient));

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(1, clientDescriptors);
		foreach (Type type in (Type[])[typeof(INetTillerClient), typeof(IDeviceSessionFactory), typeof(IDeviceLeaseCoordinator), typeof(DeviceDriverRegistry), typeof(NetTillerTelemetry)])
		{
			Assert.Equal(1, Count(services, type));
		}

		// The options validator, the driver extension validator, the feature validator of Core (which the default groups bring) and the audit mode validator of Core, each registered once.
		Assert.Equal(4, Count(services, typeof(IValidateOptions<NetTillerOptions>)));
		Assert.NotNull(provider.GetRequiredService<INetTillerCommandActivities>());
		Assert.Equal("host-from-app", provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.Host);
	}

	/// <summary>
	/// Verifies that the configuration activities use the driver registry of the host, including its <c>ConfigureDrivers</c> customizations:
	/// a push on a custom commit-model device type (served by the driver of a platform with a private candidate) is rejected before any connection is attempted, so a custom driver is guarded by its own
	/// commit model.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_AfterAddNetTillerWithACustomCommitDriver_GuardsThePushWithTheHostRegistry()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddNetTillerWithDefaultDrivers(o =>
		{
			AcceptAnyAt(o, "host-from-app");
			o.DeviceType = "custom_commit_box";
			o.Username = "automation";
			o.Password = "not-a-real-password";
		}).ConfigureDrivers(static drivers => drivers.AddAlias("custom_commit_box", "cisco_xr"));
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerConfigActivities activities = provider.GetRequiredService<INetTillerConfigActivities>();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendConfigV2Async(new DeviceConfigRequestV2(["set x"]))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("custom_commit_box", failure.Message, StringComparison.Ordinal);
		Assert.Equal(_hostDeviceTypes, provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);
		Assert.False(DeviceDriverRegistry.Default.IsSupported("custom_commit_box"));
	}

	/// <summary>
	/// Verifies that the activities of a container take the driver registry that the container holds, here a registry that the application registered with a stub driver that no built-in driver serves: the command
	/// activities name the parser platform with that registry's driver, so an activity layer that was given any other registry names another platform.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithARegistryOfTheApplicationThatHoldsAStubDriver_NamesTheParserPlatformWithThatRegistry()
	{
		// Arrange
		PlatformDescriptor stub = new() { Name = "stub_os", TemplatePlatform = "stub_template" };
		DeviceDriverRegistry own = TestRegistries.Build(drivers => drivers.AddDriver(stub, () => new DescriptorDriver(stub)));
		FakeNetTillerClient client = new() { OnSendCommand = static (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "raw text", Prompt = "r1#" }) };
		FakeCliOutputParser parser = new(static (_, _, _, _) => new ParseOutcome(ParseStatus.TemplateNotFound, [], "no template"));
		ServiceCollection services = new();
		services.AddSingleton<INetTillerClient>(client);
		services.AddSingleton(own);
		services.AddSingleton<ICliOutputParser>(parser);
		services.AddNetTiller(o =>
		{
			AcceptAnyAt(o, "host-from-app");
			o.DeviceType = "stub_os";
		});
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerCommandActivities activities = provider.GetRequiredService<INetTillerCommandActivities>();

		// Act
		_ = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }).ConfigureAwait(true);

		// Assert
		Assert.Same(own, provider.GetRequiredService<DeviceDriverRegistry>());
		Assert.Equal("stub_template", Assert.Single(parser.Calls).Platform);
	}

	/// <summary>
	/// Verifies that the reverse order (activities first, then the host's own <c>AddNetTiller</c>) also leaves one registration of everything.
	/// </summary>
	[Fact]
	public void AddNetTiller_AfterAddNetTillerActivities_AddsNoDuplicates()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());

		// Act
		services.AddNetTiller(o => o.Port = 2222).UseTextExtractTemplates(static _ => { });

		// Assert
		foreach (Type type in (Type[])[typeof(INetTillerClient), typeof(IDeviceSessionFactory), typeof(IDeviceLeaseCoordinator), typeof(ICliOutputParser), typeof(ITextExtractTemplateProvider)])
		{
			Assert.Equal(1, Count(services, type));
		}
	}
}
