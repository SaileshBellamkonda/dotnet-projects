// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureValidator"/>: problems in the feature log fail the validation of the options and the start of a host, information never does, and it runs beside the validator of the options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureValidatorTests
{
	private const string OWNER = "Contoso.NetTiller.Validator";

	private const string KEY = "acme-item";

	private const string NOTHING_TO_UPDATE_MESSAGE = "NetTiller feature problem on the seam 'governance' (key 'acme-item'): There was nothing to update, so this call changed nothing.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static void Apply(IServiceCollection services, Action<INetTillerBuilder> verbs) => verbs(services.AddNetTillerWithoutDefaultRecords(static options => options.Host = "device.example.com"));

	private static IHost HostWith(Action<INetTillerBuilder> verbs) =>
		Host.CreateDefaultBuilder().ConfigureServices((context, services) => Apply(services, verbs)).Build();

	#region The validation of the options

	/// <summary>
	/// Verifies that a problem in the log fails the validation of the options with the fixed text of the problem, naming the seam and the key and nothing else.
	/// </summary>
	[Fact]
	public void Validate_WithAProblem_FailsTheOptionsOfNetTiller()
	{
		// Arrange
		ServiceCollection services = new();
		Apply(services, static builder => _ = FeatureOperations.Update(builder, OWNER, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal([NOTHING_TO_UPDATE_MESSAGE], failure.Failures);
	}

	/// <summary>
	/// Verifies that information does not fail the validation: it appears in the catalog and nowhere else.
	/// </summary>
	[Fact]
	public void Validate_WithInformationOnly_SucceedsAndTheCatalogListsIt()
	{
		// Arrange
		ServiceCollection services = new();
		Apply(services, static builder => _ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	/// <summary>
	/// Verifies that a container in which nothing was recorded validates.
	/// </summary>
	[Fact]
	public void Validate_WithNothingRecorded_Succeeds()
	{
		// Arrange
		ServiceCollection services = new();
		Apply(services, static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		_ = provider.GetRequiredService<INetTillerClient>();
	}

	/// <summary>
	/// Verifies that a problem that a verb wrote with the public helper fails the validation too: the validator reads the findings of the log, whoever wrote them.
	/// </summary>
	[Fact]
	public void Validate_WithAProblemWrittenByTheRecordHelper_FailsTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		Apply(services, static builder => builder.RecordFinding(FeatureSeams.DRIVER, "acme-os", FeatureSeverity.Problem, "A package could not register its driver.", OWNER));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'driver' (key 'acme-os'): A package could not register its driver."], failure.Failures);
	}

	/// <summary>
	/// Verifies that the validator of the features and the validator of the options run in the same validation: the failure lists the problems of both.
	/// </summary>
	[Fact]
	public void Validate_BesideTheOptionsValidator_ReportsTheProblemsOfBoth()
	{
		// Arrange
		ServiceCollection services = new();
		Apply(services, static builder =>
		{
			_ = builder.Services.Configure<NetTillerOptions>(static options => options.MaxConcurrentSessionsPerDevice = 0);
			_ = FeatureOperations.Update(builder, OWNER, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Contains("MaxConcurrentSessionsPerDevice must be at least 1.", failure.Failures);
		Assert.Contains(NOTHING_TO_UPDATE_MESSAGE, failure.Failures);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && descriptor.ImplementationType == typeof(FeatureValidator));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && descriptor.ImplementationType == typeof(NetTillerOptionsValidator));
	}

	#endregion

	#region The start of a host

	/// <summary>
	/// Verifies that a problem in the log fails the start of a host that did not ask for the validation of the options of NetTiller on start, with the message of the problem only.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ValidateOnStart_WithAProblem_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = HostWith(static builder => _ = FeatureOperations.Update(builder, OWNER, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal([NOTHING_TO_UPDATE_MESSAGE], failure.Failures);
	}

	/// <summary>
	/// Verifies that information does not fail the start of a host.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ValidateOnStart_WithInformationOnly_StartsTheHost()
	{
		// Arrange
		using IHost host = HostWith(static builder =>
		{
			_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);
			FeatureOperations.Select(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, "first", FeatureScope.Container);
			FeatureOperations.Select(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, "second", FeatureScope.Container);
		});

		// Act
		await host.StartAsync(Ct);
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(2, host.Services.GetRequiredService<FeatureCatalog>().Findings.Count);
	}

	/// <summary>
	/// Verifies that a host in which nothing was recorded starts without the check of the features, because only a record, a finding or a requirement can make a problem.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ValidateOnStart_WithNothingRecorded_StartsTheHost_AndRegistersNoStartCheck()
	{
		// Arrange
		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		Apply(builder.Services, static _ => { });
		using IHost host = builder.Build();

		// Act
		await host.StartAsync(Ct);
		await host.StopAsync(Ct);

		// Assert
		Assert.DoesNotContain(builder.Services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<FeatureValidationOptions>));
		Assert.DoesNotContain(builder.Services, static descriptor => descriptor.ImplementationType == typeof(FeatureValidator));
	}

	/// <summary>
	/// Verifies that the check on start is registered by the first thing that is written to the log, once, and that it does not switch on the validation of the options of NetTiller on start.
	/// </summary>
	[Fact]
	public void TheStartCheck_IsRegisteredWithTheFirstWrite_AndOnlyOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		int before = services.Count(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<FeatureValidationOptions>));

		// Act
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);
		_ = builder.RecordFinding(FeatureSeams.DRIVER, "acme-os", FeatureSeverity.Information, "A remark.", OWNER);

		// Assert
		Assert.Equal(0, before);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<FeatureValidationOptions>));
	}

	#endregion
}
