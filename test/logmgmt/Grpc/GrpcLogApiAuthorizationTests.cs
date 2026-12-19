// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves that a host with an authorizer refuses a call that the interceptor did not authorize. The service is built by
/// the activator from the registrations, as the gRPC host builds it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GrpcLogApiAuthorizationTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Write_WithAnAuthorizerAndNoIdentity_IsRefused(bool allowAnonymous)
	{
		RecordingLogRepository repository = new();
		using ServiceProvider provider = Services(repository, allowAnonymous);
		GrpcLogApi api = ActivatorUtilities.CreateInstance<GrpcLogApi>(provider);

		RpcException error = await Assert.ThrowsAsync<RpcException>(
			() => api.Write(WireLogEntryFactory.Valid(), new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
		Assert.Empty(repository.Singles);
	}

	[Fact]
	public async Task Stream_WithAnAuthorizerAndNoIdentity_IsRefusedBeforeAnyWrite()
	{
		RecordingLogRepository repository = new();
		using ServiceProvider provider = Services(repository, allowAnonymous: false);
		GrpcLogApi api = ActivatorUtilities.CreateInstance<GrpcLogApi>(provider);

		RpcException error = await Assert.ThrowsAsync<RpcException>(
			() => api.Stream(new SequenceStreamReader<Core.Logging.LogEntry>(WireLogEntryFactory.ValidRange(2)), new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
		Assert.Empty(repository.Batches);
	}

	[Fact]
	public async Task Write_WithAnAuthorizerAndAnIdentity_IsStored()
	{
		RecordingLogRepository repository = new();
		using ServiceProvider provider = Services(repository, allowAnonymous: false);
		GrpcLogApi api = ActivatorUtilities.CreateInstance<GrpcLogApi>(provider);
		StubServerCallContext context = new(TestContext.Current.CancellationToken);
		context.UserState[LogCallIdentity.UserStateKey] = new LogCallIdentity(WireLogEntryFactory.ApplicationId);

		_ = await api.Write(WireLogEntryFactory.Valid(), context).ConfigureAwait(true);

		_ = Assert.Single(repository.Singles);
	}

	[Fact]
	public async Task ARefusedCall_IsWarnedAboutOnce()
	{
		RecordingLogger<GrpcLogApi> logger = new();
		GrpcLogApi api = new(new RecordingLogRepository(), Microsoft.Extensions.Options.Options.Create(new GrpcLogApiOptions()), null, logger, new RefusingAuthorizer());

		for (int call = 0; call < 2; call++)
		{
			await Assert.ThrowsAsync<RpcException>(
				() => api.Write(WireLogEntryFactory.Valid(), new StubServerCallContext(TestContext.Current.CancellationToken))).ConfigureAwait(true);
		}

		(Microsoft.Extensions.Logging.LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, level);
		Assert.Contains(nameof(LogCallAuthorizationInterceptor), message, StringComparison.Ordinal);
	}

	private static ServiceProvider Services(RecordingLogRepository repository, bool allowAnonymous)
	{
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		services.AddSingleton<ILogRepository>(repository);
		_ = services.AddLogCallAuthorization<RefusingAuthorizer>();
		_ = services.AddGrpcLogApiOptions(options => options.AllowAnonymous = allowAnonymous);

		return services.BuildServiceProvider();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
	private sealed class RefusingAuthorizer : ILogCallAuthorizer
	{
		public ValueTask<LogCallIdentity?> AuthorizeAsync(ServerCallContext context) => ValueTask.FromResult<LogCallIdentity?>(null);
	}
}
