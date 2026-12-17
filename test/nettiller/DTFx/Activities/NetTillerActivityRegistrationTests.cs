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
public sealed partial class NetTillerActivityRegistrationTests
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
