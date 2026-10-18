// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Tests that the required <see cref="DatabaseOptions"/> values are enforced when the host starts, for the default and a keyed registration,
/// rather than at the first step run.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseOptionsStartupValidationTests
{
	private const string SERVICE_KEY = "tenant-a";

	/// <summary>Verifies that startup validation fails when a required value is missing.</summary>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void StartupValidation_WithAMissingRequiredValue_ThrowsOptionsValidationException(string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey, options => options.ProviderName = "Microsoft.Data.Sqlite");

		// Act and Assert
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => Start(provider));
		Assert.Contains("DatabaseOptions.ConnectionString", string.Join(", ", exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>Verifies that startup validation fails when the provider name is missing.</summary>
	[Fact]
	public void StartupValidation_WithAMissingProviderName_ThrowsOptionsValidationException()
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey: null, options => options.ConnectionString = "Data Source=:memory:");

		// Act and Assert
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => Start(provider));
		Assert.Contains("DatabaseOptions.ProviderName", string.Join(", ", exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>Verifies that startup validation passes when every required value is present.</summary>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void StartupValidation_WithEveryRequiredValue_Succeeds(string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey, options => { options.ConnectionString = "Data Source=:memory:"; options.ProviderName = "Microsoft.Data.Sqlite"; });

		// Act
		Exception? exception = Record.Exception(() => Start(provider));

		// Assert
		Assert.Null(exception);
	}

	/// <summary>Runs the startup validation a host performs when it starts, when one is registered.</summary>
	private static void Start(ServiceProvider provider) => provider.GetService<IStartupValidator>()?.Validate();

	private static ServiceProvider Register(string? serviceKey, Action<DatabaseOptions> configure)
	{
		ServiceCollection services = [];
		if (serviceKey is null)
		{
			services.Configure<DatabaseOptions>(configure);
		}
		else
		{
			services.Configure<DatabaseOptions>(serviceKey, configure);
		}

		RecordingStepWorkerBuilder builder = new(services);
		builder.AddDatabaseSteps(serviceKey);
		return services.BuildServiceProvider();
	}
}
