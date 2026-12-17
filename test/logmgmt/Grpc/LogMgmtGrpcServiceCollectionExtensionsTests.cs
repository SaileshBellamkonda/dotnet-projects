// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves the registration helpers of the gRPC log service and the warning about calls that carry no identity.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LogMgmtGrpcServiceCollectionExtensionsTests
{
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
	private sealed class AcceptingAuthorizer : ILogCallAuthorizer
	{
		public ValueTask<LogCallIdentity?> AuthorizeAsync(ServerCallContext context) => ValueTask.FromResult<LogCallIdentity?>(new LogCallIdentity(WireLogEntryFactory.ApplicationId));
	}

	private static StubServerCallContext Context() => new(TestContext.Current.CancellationToken);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddLogCallAuthorization_RegistersTheAuthorizerTheInterceptorAndTheOptions()
	{
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["LogMgmt:Grpc:MaximumMessageLength"] = "77" }).Build());

		_ = services.AddLogCallAuthorization<AcceptingAuthorizer>();

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.IsType<AcceptingAuthorizer>(provider.GetRequiredService<ILogCallAuthorizer>());
		Assert.Same(provider.GetRequiredService<LogCallAuthorizationInterceptor>(), provider.GetRequiredService<LogCallAuthorizationInterceptor>());
		Assert.Equal(77, provider.GetRequiredService<IOptions<GrpcLogApiOptions>>().Value.MaximumMessageLength);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddLogCallAuthorization_WithNoServices_Throws()
	{
		_ = Assert.Throws<ArgumentNullException>(static () => LogMgmtGrpcServiceCollectionExtensions.AddLogCallAuthorization<AcceptingAuthorizer>(null!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddGrpcLogApiOptions_ConfiguresTheBounds()
	{
		ServiceCollection services = new();

		_ = services.AddGrpcLogApiOptions(options => options.MaximumPropertyCount = 5);

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal(5, provider.GetRequiredService<IOptions<GrpcLogApiOptions>>().Value.MaximumPropertyCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddGrpcLogApiOptions_WithNoConfigureAction_Throws()
	{
		_ = Assert.Throws<ArgumentNullException>(static () => new ServiceCollection().AddGrpcLogApiOptions(null!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithNoIdentity_LogsTheAnonymousWarningOnceForTheOptions()
	{
		RecordingLogger<GrpcLogApi> logger = new();
		IOptions<GrpcLogApiOptions> options = Options.Create(new GrpcLogApiOptions());
		GrpcLogApi first = new(new RecordingLogRepository(), options, null, logger);
		GrpcLogApi second = new(new RecordingLogRepository(), options, null, logger);

		_ = await first.Write(WireLogEntryFactory.Valid(), Context()).ConfigureAwait(true);
		_ = await first.Write(WireLogEntryFactory.Valid(), Context()).ConfigureAwait(true);
		_ = await second.Write(WireLogEntryFactory.Valid(), Context()).ConfigureAwait(true);

		(LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Contains("no authorization", message, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithNoIdentity_LogsTheAnonymousWarning()
	{
		RecordingLogger<GrpcLogApi> logger = new();
		GrpcLogApi api = new(new RecordingLogRepository(), Options.Create(new GrpcLogApiOptions()), null, logger);

		_ = await api.Stream(new SequenceStreamReader<Core.Logging.LogEntry>(WireLogEntryFactory.ValidRange(2)), Context()).ConfigureAwait(true);

		_ = Assert.Single(logger.Entries);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAllowAnonymous_LogsNoWarning()
	{
		RecordingLogger<GrpcLogApi> logger = new();
		GrpcLogApi api = new(new RecordingLogRepository(), Options.Create(new GrpcLogApiOptions { AllowAnonymous = true }), null, logger);

		_ = await api.Write(WireLogEntryFactory.Valid(), Context()).ConfigureAwait(true);

		Assert.Empty(logger.Entries);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithAnIdentity_LogsNoWarning()
	{
		RecordingLogger<GrpcLogApi> logger = new();
		GrpcLogApi api = new(new RecordingLogRepository(), Options.Create(new GrpcLogApiOptions()), null, logger);
		StubServerCallContext context = Context();
		context.UserState[LogCallIdentity.UserStateKey] = new LogCallIdentity(WireLogEntryFactory.ApplicationId);

		_ = await api.Write(WireLogEntryFactory.Valid(), context).ConfigureAwait(true);

		Assert.Empty(logger.Entries);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Write_WithNoIdentityAndNoLogger_StillStoresTheEntry()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);

		_ = await api.Write(WireLogEntryFactory.Valid(), Context()).ConfigureAwait(true);

		_ = Assert.Single(repository.Singles);
	}
}
