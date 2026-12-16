// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests for the step registration: service descriptors (keyed and unkeyed), options wiring by name, and resolution,
/// all without calling the Core <c>AddNetTiller</c> registration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerStepRegistrationTests
{
	private static readonly Type[] _stepInterfaces = [typeof(INetTillerCommandSteps), typeof(INetTillerConfigSteps), typeof(INetTillerFileSteps)];

	private static int Count(ServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(d => d.ServiceType == serviceType && (key is null ? !d.IsKeyedService : d.IsKeyedService && Equals(d.ServiceKey, key)));

	#region Descriptors

	/// <summary>
	/// Verifies that an unkeyed registration adds one transient descriptor per step interface and no keyed ones.
	/// </summary>
	[Fact]
	public void AddStepServices_Unkeyed_AddsTransientDescriptors()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		NetTillerStepRegistration.AddStepServices(services, null);

		// Assert
		foreach (Type stepInterface in _stepInterfaces)
		{
			ServiceDescriptor descriptor = Assert.Single(services, d => d.ServiceType == stepInterface);
			Assert.False(descriptor.IsKeyedService);
			Assert.Equal(ServiceLifetime.Transient, descriptor.Lifetime);
		}
	}

	/// <summary>
	/// Verifies that a keyed registration adds keyed transient descriptors only, and a blank key is treated as unkeyed.
	/// </summary>
	[Fact]
	public void AddStepServices_Keyed_AddsKeyedTransientDescriptors_AndBlankKeyIsUnkeyed()
	{
		// Arrange
		ServiceCollection keyed = new();
		ServiceCollection blank = new();

		// Act
		NetTillerStepRegistration.AddStepServices(keyed, "lab");
		NetTillerStepRegistration.AddStepServices(blank, "  ");

		// Assert
		foreach (Type stepInterface in _stepInterfaces)
		{
			ServiceDescriptor descriptor = Assert.Single(keyed, d => d.ServiceType == stepInterface);
			Assert.True(descriptor.IsKeyedService);
			Assert.Equal("lab", descriptor.ServiceKey);
			Assert.Equal(ServiceLifetime.Transient, descriptor.Lifetime);

			Assert.False(Assert.Single(blank, d => d.ServiceType == stepInterface).IsKeyedService);
		}
	}

	/// <summary>
	/// Verifies that repeating a registration, or adding a second key, never duplicates a descriptor and shares the validator and telemetry.
	/// </summary>
	[Fact]
	public void AddStepServices_IsIdempotent_AndSharesValidatorAndTelemetryAcrossKeys()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		NetTillerStepRegistration.AddStepServices(services, "lab");
		NetTillerStepRegistration.AddStepServices(services, "lab");
		NetTillerStepRegistration.AddStepServices(services, "prod");
		NetTillerStepRegistration.AddStepServices(services, null);
		NetTillerStepRegistration.AddStepServices(services, null);

		// Assert
		foreach (Type stepInterface in _stepInterfaces)
		{
			Assert.Equal(1, Count(services, stepInterface, "lab"));
			Assert.Equal(1, Count(services, stepInterface, "prod"));
			Assert.Equal(1, Count(services, stepInterface));
		}

		Assert.Equal(1, Count(services, typeof(IValidateOptions<NetTillerStepOptions>)));
		Assert.Equal(1, Count(services, typeof(NetTillerStepTelemetry)));
		Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services, d => d.ServiceType == typeof(NetTillerStepTelemetry)).Lifetime);
	}

	/// <summary>
	/// Verifies that the public extension method rejects a null builder.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_NullBuilder_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerWorkflowStepsWorkerBuilderExtensions.AddNetTillerSteps(null!));
	}

	/// <summary>
	/// Verifies that the registration helper rejects a null collection.
	/// </summary>
	[Fact]
	public void AddStepServices_NullServices_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerStepRegistration.AddStepServices(null!, null));
	}

	#endregion

	#region The table

	/// <summary>
	/// Verifies the contract of the registration: the three interfaces of the table declare exactly the eleven steps of the catalog, each with the name and version of its
	/// <c>STEP_*</c> constants, so a worker registers (and a workflow schedules) these names and no others.
	/// </summary>
	[Fact]
	public void TheStepInterfaces_DeclareExactlyTheStepsOfTheCatalog_UnderTheirConstants()
	{
		// Arrange
		(string Name, string Version)[] declared =
		[
			.. _stepInterfaces
				.SelectMany(static type => type.GetMethods())
				.Select(static method => method.GetCustomAttribute<StepAttribute>())
				.OfType<StepAttribute>()
				.Select(static attribute => (attribute.Name, attribute.Version)),
		];
		(string Name, string Version)[] catalog = [.. NetTillerOperations.Catalog.Select(static info => (info.StepName, info.StepVersion))];

		// Assert
		Assert.Equal(11, declared.Length);
		Assert.Equal([.. catalog.Order()], [.. declared.Order()]);
		Assert.Equal(declared.Length, declared.Distinct().Count());
		Assert.All(declared, static step =>
		{
			Assert.StartsWith("NetTiller/", step.Name, StringComparison.Ordinal);
			Assert.Equal(NetTillerWorkflowConstants.STEP_COMMAND_SEND_VERSION, step.Version);
		});
		Assert.Equal(
			[
				NetTillerWorkflowConstants.STEP_COMMAND_SEND_NAME,
				NetTillerWorkflowConstants.STEP_COMMAND_SEND_BATCH_NAME,
				NetTillerWorkflowConstants.STEP_CONNECTION_TEST_NAME,
				NetTillerWorkflowConstants.STEP_DEVICE_DETECT_NAME,
				NetTillerWorkflowConstants.STEP_PORT_PROFILE_NAME,
				NetTillerWorkflowConstants.STEP_CONFIG_SEND_NAME,
				NetTillerWorkflowConstants.STEP_CONFIG_GET_NAME,
				NetTillerWorkflowConstants.STEP_CONFIG_SAVE_NAME,
				NetTillerWorkflowConstants.STEP_CONFIG_COMMIT_NAME,
				NetTillerWorkflowConstants.STEP_FILE_UPLOAD_NAME,
				NetTillerWorkflowConstants.STEP_FILE_DOWNLOAD_NAME,
			],
			NetTillerOperations.Catalog.Select(static info => info.StepName));
	}

	/// <summary>
	/// Verifies that the worker registration of the table registers exactly the eleven steps of the catalog with the worker, each under the name and version of its contract constants, prefixed
	/// with the service key when there is one (a blank key counts as none), so that an interface left out of the table's registration lines is caught here and not by a workflow that waits for
	/// a step no worker runs.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	/// <param name="prefix">The prefix the registered names are expected to carry.</param>
	[Theory]
	[InlineData(null, "")]
	[InlineData(" ", "")]
	[InlineData("lab", "lab/")]
	public void AddWorkerSteps_RegistersTheStepsOfTheCatalogUnderTheirNames(string? serviceKey, string prefix)
	{
		// Arrange
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());
		(string Name, string Version)[] expected = [.. NetTillerOperations.Catalog.Select(info => (prefix + info.StepName, info.StepVersion))];

		// Act
		NetTillerStepRegistration.AddWorkerSteps(builder, serviceKey);

		// Assert
		Assert.Equal([.. expected.Order()], [.. builder.Steps.Order()]);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that the worker registration of the table refuses a missing builder.
	/// </summary>
	[Fact]
	public void AddWorkerSteps_WithoutABuilder_Throws()
		=> Assert.Throws<ArgumentNullException>(static () => NetTillerStepRegistration.AddWorkerSteps(null!, null));

	#endregion

	/// <summary>
	/// Verifies that the upload of a file is catalogued as an step that does not change the configuration of the device, so its failure carries no rollback token.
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
