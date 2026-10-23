// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the one line that the start of a host logs for the catalog: it is logged once for each start, only when a verb recorded something, with counts and nothing else, and it needs no logging to be configured.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureStartupReportTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static IHost HostWith(EventLogger logger, Action<IServiceCollection> register) =>
		new HostBuilder()
			.ConfigureServices((context, services) =>
			{
				ArgumentNullException.ThrowIfNull(context);
				_ = services.AddLogging(builder => builder.AddProvider(new SharedLoggerProvider(logger)));
				register(services);
			})
			.Build();

	private static LoggedEvent[] Lines(EventLogger logger) => [.. logger.Events.Where(static line => line.EventId == NetTillerLogEvents.Features.FEATURES_IN_FORCE)];

	private static void Register(IServiceCollection services) =>
		_ = services.AddNetTillerWithoutDefaultRecords()
			.UseAcmeLeases()
			.UseAcmeProtocol("ssh")
			.ConfigureObservability(static scope => scope.AddAcmeSink());

	#region The line

	/// <summary>
	/// Verifies that the start of a host logs the catalog once, as a source-generated event of the features block at Information, with the number of features in force and of the seams they belong to.
	/// </summary>
	[Fact]
	public async Task StartAsync_WithFeaturesRecorded_LogsTheCatalogOnce()
	{
		// Arrange
		EventLogger logger = new();
		using IHost host = HostWith(logger, Register);

		// Act
		await host.StartAsync(Ct);
		await host.StopAsync(Ct);

		// Assert
		LoggedEvent line = Assert.Single(Lines(logger));
		Assert.Equal(10002, line.EventId);
		Assert.Equal("FeaturesInForce", line.EventName);
		Assert.Equal(LogLevel.Information, line.Level);
		Assert.Equal(3, line.State["FeatureCount"]);
		Assert.Equal(3, line.State["SeamCount"]);
		Assert.Equal(0, line.State["InformationCount"]);
		Assert.Equal(0, line.State["ProblemCount"]);
		Assert.Null(line.Exception);
	}

	/// <summary>
	/// Verifies that the line holds the two counts and nothing that a package or a device could have written: no seam, key, owner or domain.
	/// </summary>
	[Fact]
	public async Task StartAsync_WithFeaturesRecorded_LogsCountsOnly()
	{
		// Arrange
		EventLogger logger = new();
		using IHost host = HostWith(logger, static services =>
		{
			Register(services);
			_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab-domain-xyz").UseAcmeProtocol("telnet");
		});

		// Act
		await host.StartAsync(Ct);

		// Assert
		LoggedEvent line = Assert.Single(Lines(logger));
		Assert.Equal(["FeatureCount", "InformationCount", "ProblemCount", "SeamCount"], [.. line.State.Keys.Where(static key => key != "{OriginalFormat}").Order(StringComparer.Ordinal)]);
		Assert.DoesNotContain("lab-domain-xyz", line.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("telnet", line.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(AcmeFeatureVerbs.OWNER, line.Message, StringComparison.Ordinal);
		Assert.Equal(4, line.State["FeatureCount"]);
	}

	/// <summary>
	/// Verifies that a feature counts once however many credential domains have it and however its seam and its key are written: the same session protocol in three domains, as <c>ssh</c>, as <c>SSH</c> and as <c>ssh</c> under a
	/// seam written in another case, is one feature of one seam.
	/// </summary>
	[Fact]
	public async Task StartAsync_WithTheSameFeatureInTwoDomainsAndInTwoCases_CountsItOnce()
	{
		// Arrange
		EventLogger logger = new();
		using IHost host = HostWith(logger, static services =>
		{
			Register(services);
			_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").UseAcmeProtocol("SSH");
			_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "ops").RecordFeature("Session-Protocol", "ssh", FeatureAction.Selected, FeatureScope.Domain, AcmeFeatureVerbs.OWNER);
		});

		// Act
		await host.StartAsync(Ct);

		// Assert
		LoggedEvent line = Assert.Single(Lines(logger));
		Assert.Equal(3, line.State["FeatureCount"]);
		Assert.Equal(3, line.State["SeamCount"]);
	}

	/// <summary>
	/// Verifies that reading the options that carry the hook again, through each way a host reads options, does not log a second line: the line is once for each start.
	/// </summary>
	[Fact]
	public async Task StartAsync_ThenReadingTheOptionsAgain_StillLogsOneLine()
	{
		// Arrange
		EventLogger logger = new();
		using IHost host = HostWith(logger, Register);

		// Act
		await host.StartAsync(Ct);
		_ = host.Services.GetRequiredService<IOptions<FeatureStartupOptions>>().Value;
		_ = host.Services.GetRequiredService<IOptionsMonitor<FeatureStartupOptions>>().CurrentValue;
		using (IServiceScope scope = host.Services.CreateScope())
		{
			_ = scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<FeatureStartupOptions>>().Value;
		}

		host.Services.GetRequiredService<IStartupValidator>().Validate();

		// Assert
		_ = Assert.Single(Lines(logger));
	}

	/// <summary>
	/// Verifies that a host in which no verb recorded anything logs no line: the hook is not registered when there is nothing to log.
	/// </summary>
	[Fact]
	public async Task StartAsync_WhenNothingWasRecorded_LogsNoLine()
	{
		// Arrange
		EventLogger logger = new();
		using IHost host = HostWith(logger, static services => services.AddNetTillerWithoutDefaultRecords());

		// Act
		await host.StartAsync(Ct);

		// Assert
		Assert.Empty(Lines(logger));
	}

	/// <summary>
	/// Verifies that a container that was not started as a host logs nothing when it is built or used, because the line belongs to the start.
	/// </summary>
	[Fact]
	public void BuildingTheContainer_WithoutStartingIt_LogsNoLine()
	{
		// Arrange
		EventLogger logger = new();
		ServiceCollection services = new();
		_ = services.AddLogging(builder => builder.AddProvider(new SharedLoggerProvider(logger)));
		Register(services);

		// Act
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_ = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Empty(Lines(logger));
	}

	/// <summary>
	/// Verifies that the start-up validation of a container without logging runs without a failure, because the logger is optional like the other loggers of NetTiller.
	/// </summary>
	[Fact]
	public void Validate_WithoutLogging_DoesNotFail()
	{
		// Arrange
		ServiceCollection services = new();
		Register(services);
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

		// Act and Assert
		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	#endregion

	#region Registration of the hook

	/// <summary>
	/// Verifies that the hook is registered by the first thing that is written to the feature log and only once for the collection, and that a collection nothing was written to has none.
	/// </summary>
	[Fact]
	public void TheHook_IsRegisteredWithTheFirstRecordAndOnlyOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		int before = services.Count(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<FeatureStartupOptions>));

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseAcmeLeases().UseAcmeProtocol("ssh").RecordFinding(FeatureSeams.DRIVER, "linux", FeatureSeverity.Information, "A selection replaced an earlier one.", AcmeFeatureVerbs.OWNER);
		int after = services.Count(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<FeatureStartupOptions>));

		// Assert
		Assert.Equal(0, before);
		Assert.Equal(1, after);
	}

	/// <summary>
	/// Verifies that a requirement, which also writes to the feature log, gets the hook too, so a host that only states what it needs still logs its catalog.
	/// </summary>
	[Fact]
	public void TheHook_IsRegisteredByARequirement()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");

		// Assert
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<FeatureStartupOptions>));
	}

	#endregion

	private sealed class SharedLoggerProvider(ILogger logger) : ILoggerProvider
	{
		public ILogger CreateLogger(string categoryName) => logger;

		public void Dispose()
		{
		}
	}
}
