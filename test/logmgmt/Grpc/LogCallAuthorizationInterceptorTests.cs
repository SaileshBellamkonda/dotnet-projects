// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves <see cref="LogCallAuthorizationInterceptor"/> refuses a caller the authorizer refuses, hands the identity to the service, and authorizes a streaming call once.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LogCallAuthorizationInterceptorTests
{
	private static readonly Guid CallerId = Guid.Parse("11111111-2222-3333-4444-555555555555");

	private sealed class FakeAuthorizer(Func<ServerCallContext, LogCallIdentity?> decide) : ILogCallAuthorizer
	{
		public int Calls { get; private set; }

		public ValueTask<LogCallIdentity?> AuthorizeAsync(ServerCallContext context)
		{
			Calls++;
			return ValueTask.FromResult(decide(context));
		}
	}

	private static StubServerCallContext Context() => new(TestContext.Current.CancellationToken);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UnaryServerHandler_WhenTheAuthorizerRefuses_ThrowsUnauthenticatedAndNeverCallsTheContinuation()
	{
		FakeAuthorizer authorizer = new(static _ => null);
		LogCallAuthorizationInterceptor interceptor = new(authorizer);
		bool continued = false;

		RpcException exception = await Assert.ThrowsAsync<RpcException>(() => interceptor.UnaryServerHandler<WireLogEntry, Empty>(
			WireLogEntryFactory.Valid(),
			Context(),
			(_, _) =>
			{
				continued = true;
				return Task.FromResult(new Empty());
			})).ConfigureAwait(true);

		Assert.Equal(StatusCode.Unauthenticated, exception.StatusCode);
		Assert.False(continued);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UnaryServerHandler_WhenTheAuthorizerAccepts_PassesTheIdentityToTheService()
	{
		FakeAuthorizer authorizer = new(static _ => new LogCallIdentity(CallerId));
		LogCallAuthorizationInterceptor interceptor = new(authorizer);
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		WireLogEntry request = WireLogEntryFactory.Valid();
		request.ApplicationId = string.Empty;

		_ = await interceptor.UnaryServerHandler<WireLogEntry, Empty>(request, Context(), api.Write).ConfigureAwait(true);

		Assert.Equal(CallerId, Assert.Single(repository.Singles).ApplicationId);
		Assert.Equal(1, authorizer.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClientStreamingServerHandler_WhenTheAuthorizerRefuses_ThrowsUnauthenticatedAndReadsNoEntry()
	{
		FakeAuthorizer authorizer = new(static _ => null);
		LogCallAuthorizationInterceptor interceptor = new(authorizer);
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);

		RpcException exception = await Assert.ThrowsAsync<RpcException>(() => interceptor.ClientStreamingServerHandler<WireLogEntry, Empty>(
			new SequenceStreamReader<WireLogEntry>(WireLogEntryFactory.ValidRange(3)),
			Context(),
			api.Stream)).ConfigureAwait(true);

		Assert.Equal(StatusCode.Unauthenticated, exception.StatusCode);
		Assert.Empty(repository.Batches);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClientStreamingServerHandler_AuthorizesTheCallOnceAndNotPerEntry()
	{
		FakeAuthorizer authorizer = new(static _ => new LogCallIdentity(CallerId));
		LogCallAuthorizationInterceptor interceptor = new(authorizer);
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		List<WireLogEntry> entries = WireLogEntryFactory.ValidRange(5);
		foreach (WireLogEntry entry in entries)
		{
			entry.ApplicationId = string.Empty;
		}

		_ = await interceptor.ClientStreamingServerHandler<WireLogEntry, Empty>(new SequenceStreamReader<WireLogEntry>(entries), Context(), api.Stream).ConfigureAwait(true);

		Assert.Equal(1, authorizer.Calls);
		Assert.All(Assert.Single(repository.Batches), entry => Assert.Equal(CallerId, entry.ApplicationId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stream_WithAnIdentityAndAForeignApplicationId_StoresTheEntriesBeforeItThenThrowsPermissionDenied()
	{
		FakeAuthorizer authorizer = new(static _ => new LogCallIdentity(WireLogEntryFactory.ApplicationId));
		LogCallAuthorizationInterceptor interceptor = new(authorizer);
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		List<WireLogEntry> entries = WireLogEntryFactory.ValidRange(2);
		WireLogEntry foreign = WireLogEntryFactory.Valid("foreign");
		foreign.ApplicationId = CallerId.ToString();
		entries.Add(foreign);

		RpcException exception = await Assert.ThrowsAsync<RpcException>(() => interceptor.ClientStreamingServerHandler<WireLogEntry, Empty>(new SequenceStreamReader<WireLogEntry>(entries), Context(), api.Stream)).ConfigureAwait(true);

		Assert.Equal(StatusCode.PermissionDenied, exception.StatusCode);
		Assert.Contains("index 2", exception.Status.Detail, StringComparison.Ordinal);
		Assert.Equal(2, Assert.Single(repository.Batches).Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithoutAnAuthorizer_Throws()
	{
		_ = Assert.Throws<ArgumentNullException>(static () => new LogCallAuthorizationInterceptor(null!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Identity_WithTheZeroGuid_Throws()
	{
		_ = Assert.Throws<ArgumentException>(static () => new LogCallIdentity(Guid.Empty));
	}
}
