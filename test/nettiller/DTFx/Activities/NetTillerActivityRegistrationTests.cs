// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for the activity registration: service descriptors (keyed and unkeyed), options wiring by name, and resolution,
/// all without calling the Core <c>AddNetTiller</c> registration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerActivityRegistrationTests
{
	private static readonly Type[] _activityInterfaces = [typeof(INetTillerCommandActivities), typeof(INetTillerConfigActivities), typeof(INetTillerFileActivities)];

	private static int Count(ServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(d => d.ServiceType == serviceType && (key is null ? !d.IsKeyedService : d.IsKeyedService && Equals(d.ServiceKey, key)));

	#region Descriptors

	/// <summary>
	/// Verifies that an unkeyed registration adds one transient descriptor per activity interface and no keyed ones.
	/// </summary>
	[Fact]
	public void AddActivityServices_Unkeyed_AddsTransientDescriptors()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		NetTillerActivityRegistration.AddActivityServices(services, null);

		// Assert
		foreach (Type activityInterface in _activityInterfaces)
		{
			ServiceDescriptor descriptor = Assert.Single(services, d => d.ServiceType == activityInterface);
			Assert.False(descriptor.IsKeyedService);
			Assert.Equal(ServiceLifetime.Transient, descriptor.Lifetime);
		}
	}

	/// <summary>
	/// Verifies that a keyed registration adds keyed transient descriptors only, and a blank key is treated as unkeyed.
	/// </summary>
	[Fact]
	public void AddActivityServices_Keyed_AddsKeyedTransientDescriptors_AndBlankKeyIsUnkeyed()
	{
		// Arrange
		ServiceCollection keyed = new();
		ServiceCollection blank = new();

		// Act
		NetTillerActivityRegistration.AddActivityServices(keyed, "lab");
		NetTillerActivityRegistration.AddActivityServices(blank, "  ");

		// Assert
		foreach (Type activityInterface in _activityInterfaces)
		{
			ServiceDescriptor descriptor = Assert.Single(keyed, d => d.ServiceType == activityInterface);
			Assert.True(descriptor.IsKeyedService);
			Assert.Equal("lab", descriptor.ServiceKey);
			Assert.Equal(ServiceLifetime.Transient, descriptor.Lifetime);

			Assert.False(Assert.Single(blank, d => d.ServiceType == activityInterface).IsKeyedService);
		}
	}

	/// <summary>
	/// Verifies that repeating a registration, or adding a second key, never duplicates a descriptor and shares the validator and telemetry.
	/// </summary>
	[Fact]
	public void AddActivityServices_IsIdempotent_AndSharesValidatorAndTelemetryAcrossKeys()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		NetTillerActivityRegistration.AddActivityServices(services, "lab");
		NetTillerActivityRegistration.AddActivityServices(services, "lab");
		NetTillerActivityRegistration.AddActivityServices(services, "prod");
		NetTillerActivityRegistration.AddActivityServices(services, null);
		NetTillerActivityRegistration.AddActivityServices(services, null);

		// Assert
		foreach (Type activityInterface in _activityInterfaces)
		{
			Assert.Equal(1, Count(services, activityInterface, "lab"));
			Assert.Equal(1, Count(services, activityInterface, "prod"));
			Assert.Equal(1, Count(services, activityInterface));
		}

		Assert.Equal(1, Count(services, typeof(IValidateOptions<NetTillerActivityOptions>)));
		Assert.Equal(1, Count(services, typeof(NetTillerActivityTelemetry)));
		Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services, d => d.ServiceType == typeof(NetTillerActivityTelemetry)).Lifetime);
	}

	/// <summary>
	/// Verifies that the public extension method rejects a null builder.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_NullBuilder_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddNetTillerActivities(null!));
	}

	/// <summary>
	/// Verifies that the registration helper rejects a null collection.
	/// </summary>
	[Fact]
	public void AddActivityServices_NullServices_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerActivityRegistration.AddActivityServices(null!, null));
	}

	#endregion

	#region The table

	/// <summary>
	/// Verifies the contract of the registration: the three interfaces of the table declare exactly the eleven activities of the catalog, each with the name and version of its
	/// <c>ACT_*</c> constants, so a worker registers (and an orchestration schedules) these names and no others.
	/// </summary>
	[Fact]
	public void TheActivityInterfaces_DeclareExactlyTheActivitiesOfTheCatalog_UnderTheirConstants()
	{
		// Arrange
		(string Name, string Version)[] declared =
		[
			.. _activityInterfaces
				.SelectMany(static type => type.GetMethods())
				.Select(static method => method.GetCustomAttribute<ActivityAttribute>())
				.OfType<ActivityAttribute>()
				.Select(static attribute => (attribute.Name!, attribute.Version!)),
		];
		(string Name, string Version)[] catalog = [.. NetTillerOperations.Catalog.Select(static info => (info.ActivityName, info.ActivityVersion))];

		// Assert
		Assert.Equal(11, declared.Length);
		Assert.Equal([.. catalog.Order()], [.. declared.Order()]);
		Assert.Equal(declared.Length, declared.Distinct().Count());
		Assert.All(declared, static activity =>
		{
			Assert.StartsWith("NetTiller/", activity.Name, StringComparison.Ordinal);
			Assert.Equal(NetTillerDTFxConstants.ACT_COMMAND_SEND_VERSION, activity.Version);
		});
		Assert.Equal(
			[
				NetTillerDTFxConstants.ACT_COMMAND_SEND_NAME,
				NetTillerDTFxConstants.ACT_COMMAND_SEND_BATCH_NAME,
				NetTillerDTFxConstants.ACT_CONNECTION_TEST_NAME,
				NetTillerDTFxConstants.ACT_DEVICE_DETECT_NAME,
				NetTillerDTFxConstants.ACT_PORT_PROFILE_NAME,
				NetTillerDTFxConstants.ACT_CONFIG_SEND_NAME,
				NetTillerDTFxConstants.ACT_CONFIG_GET_NAME,
				NetTillerDTFxConstants.ACT_CONFIG_SAVE_NAME,
				NetTillerDTFxConstants.ACT_CONFIG_COMMIT_NAME,
				NetTillerDTFxConstants.ACT_FILE_UPLOAD_NAME,
				NetTillerDTFxConstants.ACT_FILE_DOWNLOAD_NAME,
			],
			NetTillerOperations.Catalog.Select(static info => info.ActivityName));
	}

	/// <summary>
	/// Verifies that the worker registration of the table registers exactly the eleven activities of the catalog with the worker, each under the name and version of its contract constants, prefixed
	/// with the service key when there is one (a blank key counts as none), so that an interface left out of the table's registration lines is caught here and not by an orchestration that waits for
	/// an activity no worker runs.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	/// <param name="prefix">The prefix the registered names are expected to carry.</param>
	[Theory]
	[InlineData(null, "")]
	[InlineData(" ", "")]
	[InlineData("lab", "lab/")]
	public void AddWorkerActivities_RegistersTheActivitiesOfTheCatalogUnderTheirNames(string? serviceKey, string prefix)
	{
		// Arrange
		ServiceCollection services = new();
		(string Name, string Version)[] expected = [.. NetTillerOperations.Catalog.Select(info => (prefix + info.ActivityName, info.ActivityVersion))];

		// Act
		services.AddDurableTaskWorker(builder => NetTillerActivityRegistration.AddWorkerActivities(builder, serviceKey));

		// Assert
		(string Name, string Version)[] registered =
		[
			.. services
				.Select(static descriptor => descriptor.ImplementationInstance)
				.OfType<ObjectCreator<TaskActivity>>()
				.Select(static creator => (creator.Name, creator.Version)),
		];
		Assert.Equal([.. expected.Order()], [.. registered.Order()]);
	}

	/// <summary>
	/// Verifies that the worker registration of the table refuses a missing builder.
	/// </summary>
	[Fact]
	public void AddWorkerActivities_WithoutABuilder_Throws()
		=> Assert.Throws<ArgumentNullException>(static () => NetTillerActivityRegistration.AddWorkerActivities(null!, null));

	#endregion

	#region Resolution

	/// <summary>
	/// Verifies that the unkeyed activities resolve with the unnamed options and the unkeyed client.
	/// </summary>
	[Fact]
	public async Task Unkeyed_ResolvesWithUnnamedOptionsAndClient()
	{
		// Arrange
		FakeNetTillerClient client = new();
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(client);
		services.Configure<NetTillerOptions>(o => o.Host = "default-host");
		NetTillerActivityRegistration.AddActivityServices(services, null);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		INetTillerCommandActivities commands = provider.GetRequiredService<INetTillerCommandActivities>();
		await commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock")).ConfigureAwait(true);

		// Assert
		Assert.IsType<NetTillerCommandActivities>(commands);
		Assert.IsType<NetTillerConfigActivities>(provider.GetRequiredService<INetTillerConfigActivities>());
		Assert.IsType<NetTillerFileActivities>(provider.GetRequiredService<INetTillerFileActivities>());
		Assert.Equal("default-host", Assert.Single(client.Commands).Target.Host);
	}

	/// <summary>
	/// Verifies that a keyed registration reads the options named by the key and the client registered under it,
	/// and coexists with an unkeyed registration without crossing over.
	/// </summary>
	[Fact]
	public async Task Keyed_ResolvesWithNamedOptionsAndKeyedClient_AndCoexistsWithUnkeyed()
	{
		// Arrange
		FakeNetTillerClient defaultClient = new();
		FakeNetTillerClient labClient = new();
		FakeNetTillerClient prodClient = new();
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(defaultClient);
		services.AddKeyedSingleton<INetTillerClient>("lab", labClient);
		services.AddKeyedSingleton<INetTillerClient>("prod", prodClient);
		services.Configure<NetTillerOptions>(o => o.Host = "default-host");
		services.Configure<NetTillerOptions>("lab", o => o.Host = "lab-host");
		services.Configure<NetTillerOptions>("prod", o => o.Host = "prod-host");
		NetTillerActivityRegistration.AddActivityServices(services, null);
		NetTillerActivityRegistration.AddActivityServices(services, "lab");
		NetTillerActivityRegistration.AddActivityServices(services, "prod");
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		await provider.GetRequiredService<INetTillerCommandActivities>().SendCommandV2Async(new DeviceCommandRequestV2("a")).ConfigureAwait(true);
		await provider.GetRequiredKeyedService<INetTillerCommandActivities>("lab").SendCommandV2Async(new DeviceCommandRequestV2("b")).ConfigureAwait(true);
		await provider.GetRequiredKeyedService<INetTillerCommandActivities>("prod").SendCommandV2Async(new DeviceCommandRequestV2("c")).ConfigureAwait(true);

		// Assert
		Assert.Equal(("default-host", "a"), (defaultClient.Commands.Single().Target.Host, defaultClient.Commands.Single().Command));
		Assert.Equal(("lab-host", "b"), (labClient.Commands.Single().Target.Host, labClient.Commands.Single().Command));
		Assert.Equal(("prod-host", "c"), (prodClient.Commands.Single().Target.Host, prodClient.Commands.Single().Command));
	}

	/// <summary>
	/// Verifies that the registration asks the secrets contributors of the credential domain (the unkeyed ones for an unkeyed registration, the ones registered under the key for a keyed one) and scrubs their
	/// secrets from a failure, without crossing from one domain to the other.
	/// </summary>
	[Fact]
	public async Task Resolution_ScrubsTheSecretsOfTheContributorsOfItsOwnDomain()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException("bastion refused default-jump-secret and lab-jump-secret")) };
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(failing);
		services.AddKeyedSingleton<INetTillerClient>("lab", failing);
		services.Configure<NetTillerOptions>(o => o.Host = "default-host");
		services.Configure<NetTillerOptions>("lab", o => o.Host = "lab-host");
		services.AddSingleton<ISecretsContributor>(new FixedSecretsContributor("default-jump-secret"));
		services.AddKeyedSingleton<ISecretsContributor>("lab", new FixedSecretsContributor("lab-jump-secret"));
		NetTillerActivityRegistration.AddActivityServices(services, null);
		NetTillerActivityRegistration.AddActivityServices(services, "lab");
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceCommandRequestV2 request = new("show clock");

		// Act
		DurableTaskFailureException defaultFailure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => provider.GetRequiredService<INetTillerCommandActivities>().SendCommandV2Async(request)).ConfigureAwait(true);
		DurableTaskFailureException labFailure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => provider.GetRequiredKeyedService<INetTillerCommandActivities>("lab").SendCommandV2Async(request)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] bastion refused *** and lab-jump-secret", defaultFailure.Message);
		Assert.Equal("[NT:ConnectFailed] bastion refused default-jump-secret and ***", labFailure.Message);
	}

	/// <summary>
	/// Verifies that every contributor of the domain is asked, that the secrets of all of them are scrubbed, and that a keyed domain does not fall back to the contributors of the default one.
	/// </summary>
	[Fact]
	public async Task Resolution_AsksEveryContributorOfTheDomain_AndNeverTheOnesOfAnotherDomain()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException("refused first-secret second-secret default-only-secret")) };
		FixedSecretsContributor defaultOnly = new("default-only-secret");
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddKeyedSingleton<INetTillerClient>("lab", failing);
		services.Configure<NetTillerOptions>("lab", o => o.Host = "lab-host");
		services.AddSingleton<ISecretsContributor>(defaultOnly);
		services.AddKeyedSingleton<ISecretsContributor>("lab", new FixedSecretsContributor("first-secret"));
		services.AddKeyedSingleton<ISecretsContributor>("lab", new FixedSecretsContributor("second-secret", null));
		NetTillerActivityRegistration.AddActivityServices(services, "lab");
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => provider.GetRequiredKeyedService<INetTillerCommandActivities>("lab").SendCommandV2Async(new DeviceCommandRequestV2("show clock"))).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] refused *** *** default-only-secret", failure.Message);
		Assert.Equal(0, defaultOnly.Calls);
	}

	/// <summary>
	/// Verifies that the contributors are asked each time the activities are resolved and not once at registration, so a value they supply later is scrubbed by the next resolution.
	/// </summary>
	[Fact]
	public async Task Resolution_AsksTheContributorsAgainOnEveryResolution()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException("refused rotated-secret")) };
		FixedSecretsContributor contributor = new("original-secret");
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(failing);
		services.Configure<NetTillerOptions>(o => o.Host = "default-host");
		services.AddSingleton<ISecretsContributor>(contributor);
		NetTillerActivityRegistration.AddActivityServices(services, null);
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceCommandRequestV2 request = new("show clock");

		// Act
		DurableTaskFailureException before = await Assert.ThrowsAsync<DurableTaskFailureException>(() => provider.GetRequiredService<INetTillerCommandActivities>().SendCommandV2Async(request)).ConfigureAwait(true);
		contributor.Secrets = ["rotated-secret"];
		DurableTaskFailureException after = await Assert.ThrowsAsync<DurableTaskFailureException>(() => provider.GetRequiredService<INetTillerCommandActivities>().SendCommandV2Async(request)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] refused rotated-secret", before.Message);
		Assert.Equal("[NT:ConnectFailed] refused ***", after.Message);
		Assert.Equal(2, contributor.Calls);
	}

	/// <summary>
	/// Verifies that a registration without any contributor still resolves (a domain whose protocol has no secrets registers none) and scrubs the Core secrets.
	/// </summary>
	[Fact]
	public async Task Resolution_WithoutContributors_StillResolvesAndScrubsTheCoreSecrets()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException($"refused {TestHarness.PASSWORD}")) };
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(failing);
		services.Configure<NetTillerOptions>(o =>
		{
			o.Host = "default-host";
			o.Password = TestHarness.PASSWORD;
		});
		NetTillerActivityRegistration.AddActivityServices(services, null);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => provider.GetRequiredService<INetTillerCommandActivities>().SendCommandV2Async(new DeviceCommandRequestV2("show clock"))).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] refused ***", failure.Message);
	}

	/// <summary>
	/// Verifies that a keyed-only registration does not answer for the unkeyed interfaces.
	/// </summary>
	[Fact]
	public void Keyed_DoesNotResolveUnkeyed()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddKeyedSingleton<INetTillerClient>("lab", new FakeNetTillerClient());
		NetTillerActivityRegistration.AddActivityServices(services, "lab");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Null(provider.GetService<INetTillerCommandActivities>());
		Assert.NotNull(provider.GetKeyedService<INetTillerCommandActivities>("lab"));
		Assert.Null(provider.GetKeyedService<INetTillerCommandActivities>("other"));
	}

	/// <summary>
	/// Verifies that activity options are read under the service key: a keyed override policy applies only to its own key.
	/// </summary>
	[Fact]
	public async Task Keyed_ActivityOptionsAreReadByName()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(new FakeNetTillerClient());
		services.AddKeyedSingleton<INetTillerClient>("locked", new FakeNetTillerClient());
		services.Configure<NetTillerOptions>(o => o.Host = "h");
		services.Configure<NetTillerOptions>("locked", o => o.Host = "h");
		services.Configure<NetTillerActivityOptions>(o => o.AllowRequestConnectionOverride = true);
		services.Configure<NetTillerActivityOptions>("locked", o => o.AllowRequestConnectionOverride = false);
		NetTillerActivityRegistration.AddActivityServices(services, null);
		NetTillerActivityRegistration.AddActivityServices(services, "locked");
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceCommandRequestV2 request = new("x", new DeviceConnectionOverrideV2("other"));

		// Act
		await provider.GetRequiredService<INetTillerCommandActivities>().SendCommandV2Async(request).ConfigureAwait(true);
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => provider.GetRequiredKeyedService<INetTillerCommandActivities>("locked").SendCommandV2Async(request)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that invalid activity options for a key fail when the activities are resolved, through the registered validator.
	/// </summary>
	[Fact]
	public void Keyed_InvalidActivityOptions_FailValidationOnResolve()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddKeyedSingleton<INetTillerClient>("bad", new FakeNetTillerClient());
		services.Configure<NetTillerActivityOptions>("bad", o => o.ActivityTimeout = TimeSpan.Zero);
		NetTillerActivityRegistration.AddActivityServices(services, "bad");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredKeyedService<INetTillerCommandActivities>("bad"));

		// Assert
		Assert.Contains("ActivityTimeout", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a registered parser, meter factory, and time provider are picked up, while none of them is required.
	/// </summary>
	[Fact]
	public async Task OptionalServices_AreUsedWhenRegistered()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "raw" }) };
		FakeCliOutputParser parser = new((_, _, _, _) => new ParseOutcome(ParseStatus.Parsed, []));
		using TestMeterFactory meterFactory = new();
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(client);
		services.AddSingleton<ICliOutputParser>(parser);
		services.AddSingleton<IMeterFactory>(meterFactory);
		services.AddSingleton<TimeProvider>(new ManualTimeProvider());
		services.Configure<NetTillerOptions>(o => o.Host = "h");
		NetTillerActivityRegistration.AddActivityServices(services, null);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceCommandResultV2 result = await provider.GetRequiredService<INetTillerCommandActivities>()
			.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ParseOutput }).ConfigureAwait(true);

		// Assert
		Assert.Single(parser.Calls);
		Assert.NotNull(result.Parsed);
		Assert.Single(meterFactory.Meters);
	}

	/// <summary>
	/// Verifies that resolving the activities fails clearly when no Core client is registered, rather than at call time.
	/// </summary>
	[Fact]
	public void MissingClient_FailsOnResolve()
	{
		// Arrange
		ServiceCollection services = new();
		NetTillerActivityRegistration.AddActivityServices(services, null);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Throws<InvalidOperationException>(provider.GetRequiredService<INetTillerCommandActivities>);
	}

	#endregion

	/// <summary>
	/// Verifies that the upload of a file is catalogued as an activity that does not change the configuration of the device, so its failure carries no rollback token.
	/// </summary>
	[Fact]
	public void Catalog_ListsTheFileUploadAsNotChangingTheConfiguration()
	{
		// Act
		NetTillerOperations.OperationInfo upload = Assert.Single(NetTillerOperations.Catalog, static info => info.Operation == NetTillerOperations.FILE_UPLOAD);

		// Assert
		Assert.False(upload.ChangesDevice);
	}
}
