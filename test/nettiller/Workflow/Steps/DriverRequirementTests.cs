// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Drivers;
using GoldBull.NetTiller.Drivers.Linux;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of the start-up check of the drivers of the workflow steps: a host that registered no driver beyond the generic ones fails the validation at start with fixed text, a host that registered one starts, whichever verb added it,
/// and the registration of the steps adds no driver itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverRequirementTests
{
	private const string MESSAGE = "The NetTiller workflow steps need a driver beyond the generic one, and only the generic drivers are registered. Register the drivers of the platforms of the host with ConfigureDrivers: the Add...Driver verbs, or AddDefaultDrivers.";

	private static readonly PlatformDescriptor _stub = new() { Name = "stub_os" };

	private static ServiceProvider Build(Action<IServiceCollection> configure)
	{
		ServiceCollection services = new();

		// The parser is the host's own, so the failure of a missing parser never joins the one under test.
		_ = services.AddNetTiller().UseOutputParser<HostParser>();
		configure(services);
		return services.BuildServiceProvider();
	}

	// The failures that the validation at the start of a host reports, which is what a Generic Host runs.
	private static string[] StartupFailures(ServiceProvider provider)
	{
		try
		{
			provider.GetRequiredService<IStartupValidator>().Validate();
			return [];
		}
		catch (OptionsValidationException failure)
		{
			return [.. failure.Failures];
		}
		catch (AggregateException failure)
		{
			return [.. failure.InnerExceptions.OfType<OptionsValidationException>().SelectMany(static inner => inner.Failures)];
		}
	}

	/// <summary>Verifies that a host with the generic drivers only fails at start with the fixed text, once, and that the registration of the steps adds no driver of its own.</summary>
	[Fact]
	public void AddNetTillerSteps_WithTheGenericDriversOnly_FailsAtStartWithTheFixedText()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddWorkflowWorker(builder => builder.AddNetTillerSteps()));

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Equal([MESSAGE], failures);
		Assert.Equal(["endpoint_only", "generic", "generic_termserver", "terminal_server"], provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);
	}

	/// <summary>Verifies that a host that added the driver of a vendor package with its verb starts.</summary>
	[Fact]
	public void AddNetTillerSteps_WithTheVerbOfAVendorPackage_Starts()
	{
		// Arrange
		using ServiceProvider provider = Build(static services =>
		{
			services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
			_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Empty(failures);
		Assert.True(provider.GetRequiredService<DeviceDriverRegistry>().IsSupported("linux"));
	}

	/// <summary>Verifies that a host that added the default drivers starts.</summary>
	[Fact]
	public void AddNetTillerSteps_WithTheDefaultDrivers_Starts()
	{
		// Arrange
		using ServiceProvider provider = Build(static services =>
		{
			services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
			_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers());
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>Verifies that a host that added a driver of its own starts, whichever is registered first.</summary>
	/// <param name="driverFirst">Whether the host added the driver before it registered the workflow steps.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddNetTillerSteps_WithADriverOfTheHost_Starts(bool driverFirst)
	{
		// Arrange
		using ServiceProvider provider = Build(services =>
		{
			if (driverFirst)
			{
				_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDriver(_stub, static () => new DescriptorDriver(_stub)));
			}

			services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
			if (!driverFirst)
			{
				_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDriver(_stub, static () => new DescriptorDriver(_stub)));
			}
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>Verifies that the drivers are one set for the container: several credential domains of one container report the failure once, and one driver satisfies them all.</summary>
	[Fact]
	public void AddNetTillerSteps_ForSeveralCredentialDomains_JudgesTheDriversOfTheContainerOnce()
	{
		// Arrange
		using ServiceProvider without = Build(static services => services.AddWorkflowWorker(builder => builder.AddNetTillerSteps("lab").AddNetTillerSteps("prod")));
		using ServiceProvider with = Build(static services =>
		{
			services.AddWorkflowWorker(builder => builder.AddNetTillerSteps("lab").AddNetTillerSteps("prod"));
			_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
		});

		// Act & Assert
		Assert.Equal([MESSAGE], StartupFailures(without));
		Assert.Empty(StartupFailures(with));
	}

	/// <summary>Verifies that an alias of the generic platform is no driver beyond it: the check judges the platform a key names, so a host that only gave the generic platform another name still fails.</summary>
	[Fact]
	public void AddNetTillerSteps_WithAnAliasOfTheGenericPlatformOnly_FailsAtStart()
	{
		// Arrange
		using ServiceProvider provider = Build(static services =>
		{
			services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
			_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddAlias("console_server", "generic"));
		});

		// Act
		string[] failures = StartupFailures(provider);

		// Assert
		Assert.Equal([MESSAGE], failures);
		Assert.True(provider.GetRequiredService<DeviceDriverRegistry>().IsSupported("console_server"));
	}

	/// <summary>Verifies that a registry that the application registered is judged as it is: one that holds a driver beyond the generic ones starts, and one that holds the generic ones only fails.</summary>
	[Fact]
	public void AddNetTillerSteps_WithARegistryOfTheApplication_JudgesThatRegistry()
	{
		// Arrange
		DeviceDriverRegistry withDriver = TestRegistries.Build(static drivers => drivers.AddDriver(_stub, static () => new DescriptorDriver(_stub)));
		DeviceDriverRegistry genericOnly = TestRegistries.Build(static drivers =>
		{
#pragma warning disable GBNP0001 // The registry of the test holds the experimental drivers, which this takes out too.
			_ = drivers.RemoveDefaultDrivers().RemoveHuaweiDrivers();
#pragma warning restore GBNP0001
		});
		using ServiceProvider started = Build(services =>
		{
			services.AddSingleton(withDriver);
			services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		});
		using ServiceProvider refused = Build(services =>
		{
			services.AddSingleton(genericOnly);
			services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		});

		// Act & Assert
		Assert.Empty(StartupFailures(started));
		Assert.Equal([MESSAGE], StartupFailures(refused));
		Assert.Equal(["endpoint_only", "generic", "generic_termserver", "terminal_server"], genericOnly.DeviceTypes);
	}

	/// <summary>Verifies that a container that serves no driver registry holds no driver: the check fails with the fixed text instead of passing for a registry it could not ask.</summary>
	[Fact]
	public void Validate_WithAContainerThatServesNoRegistry_FailsWithTheFixedText()
	{
		// Arrange
		using ServiceProvider empty = new ServiceCollection().BuildServiceProvider();
		DriverRequirement requirement = new(empty);

		// Act
		ValidateOptionsResult result = requirement.Validate(null, new DriverRequirementOptions());

		// Assert
		Assert.Equal(MESSAGE, Assert.Single(result.Failures!));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the dependency injection container.")]
	private sealed class HostParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => new(ParseStatus.TemplateNotFound, []);
	}
}
