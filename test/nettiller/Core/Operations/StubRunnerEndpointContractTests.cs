// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests run the experimental endpoint contract
#pragma warning disable GBNP0004 // the stub implements the experimental member for streams

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Runs <see cref="EndpointContractScenarios"/> against a runner that does the work of an operation and nothing else: no lease slot, no pool, no guard, no policy, no gate, no dry run, no audit and no telemetry. Every
/// scenario must fail against it and name itself, which shows that each one notices a runner that leaves its clause out.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease of the stub owns what is created for it and disposes it.")]
public sealed class StubRunnerEndpointContractTests
{
	/// <summary>Gets the names of the scenarios.</summary>
	public static TheoryData<string> Scenarios => [.. EndpointContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>
	/// Verifies that a scenario fails against the stub runner, with its name in the message.
	/// </summary>
	/// <param name="name">The scenario.</param>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_AgainstTheStubRunner_Fails(string name)
	{
		// Arrange
		await using Harness harness = new();

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(
			() => EndpointContractScenarios.Find(name).RunAsync(harness, TestContext.Current.CancellationToken));

		// Assert
		Assert.StartsWith($"{name}: ", violation.Message, StringComparison.Ordinal);
	}

	private sealed class StubRunner : IDeviceOperationRunner
	{
		public async ValueTask<DeviceEndpointLease> OpenEndpointAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default)
		{
			string host = request.Target.Host!;
			ResolvedEndpoint endpoint = new(request.Descriptor.Key, host, request.Descriptor.DefaultPort, host, host, "linux", null, null);
			DeviceEndpointConnectContext context = new(endpoint, request.Target.Credentials!, null, TimeSpan.FromSeconds(5), TimeProvider.System, NullLogger.Instance);
			DeviceEndpointConnection connection = await request.Connect(context, cancellationToken);
			BoundedCloser closer = new(TimeSpan.FromSeconds(5), null, null, endpoint.Host, endpoint.Port, endpoint.DeviceType);
			LeaseCapabilities capabilities = new(new ListCapabilityRegistry(), endpoint.DeviceType, TransportDescriptor.ForSshLike(), InertDeviceTransport.Instance, closer);
			return new DeviceEndpointLease(endpoint, connection.Info, connection.Connection, 1, capabilities, closer, static () => ValueTask.CompletedTask);
		}

		public async ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(DeviceEndpointLease lease, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken = default)
		{
			ResolvedEndpoint endpoint = lease.Endpoint;
			DeviceOperationContext context = new(DeviceOperationKind.Management, endpoint.Host, endpoint.Port, endpoint.DeviceType, endpoint.Identity, null, null, endpoint.Protocol, spec.ItemCount, null);
			T value = await work(new DeviceOperationScope(context, lease, TimeProvider.System, NullLogger.Instance), cancellationToken);
			return new DeviceOperationOutcome<T>(true, value, null);
		}

		public async ValueTask<DeviceOperationOutcome<T>> RunAsync<T>(DeviceEndpointRequest request, DeviceOperationSpec spec, Func<DeviceOperationScope, CancellationToken, ValueTask<T>> work, CancellationToken cancellationToken = default)
		{
			await using DeviceEndpointLease lease = await OpenEndpointAsync(request, cancellationToken);
			return await RunAsync(lease, spec, work, cancellationToken);
		}

		public async ValueTask<DeviceProbeResult> ProbeAsync(DeviceEndpointRequest request, CancellationToken cancellationToken = default)
		{
			await using DeviceEndpointLease lease = await OpenEndpointAsync(request, cancellationToken);
			return new DeviceProbeResult { Connected = true, Host = lease.Endpoint.Host };
		}

		// A runner without streams: every scenario that opens one must notice.
		public ValueTask<DeviceEventStream<TEvent>> OpenStreamAsync<TEvent>(
			DeviceEndpointLease lease,
			DeviceOperationSpec spec,
			Func<DeviceOperationScope, CancellationToken, ValueTask<IAsyncEnumerable<TEvent>>> open,
			DeviceStreamOptions? options = null,
			CancellationToken cancellationToken = default) =>
			throw new NotSupportedException("The stub runner opens no stream.");
	}

	private sealed class AllowingPolicy : ICommandPolicy
	{
		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) => CommandPolicyDecision.Allow();
	}

	private sealed class Harness : IEndpointContractHarness
	{
		private readonly InMemoryEndpointDevice _device = new InMemoryEndpointDevice().Reply(static _ => true, "reply-fake");

		private readonly ServiceProvider _services = new ServiceCollection().AddNetTiller().Services.BuildServiceProvider();

		private readonly DeviceEndpointDescriptor _descriptor = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token };

		private readonly StubRunner _runner = new();

		public EndpointContractCapabilities Capabilities { get; } = new() { SupportsStreams = true };

		public IDeviceOperationRunner Runner => _runner;

		public IDeviceOperationRunner FailClosedRunner => _runner;

		public IDeviceOperationRunner RunnerWithoutApprovalHook => _runner;

		public IDeviceOperationRunner RunnerWithRedactedOutput => _runner;

		public IDeviceOperationRunner? RunnerWithResilience => _runner;

		public ICommandPolicy? PolicyDenyingWrites { get; } = new AllowingPolicy();

		public IDeviceOperationRunner? RunnerWithDenyLists => _runner;

		public RecordingSinks Sinks { get; } = new(new object());

		public LoopbackDeviceBase Device => _device;

		public NetTillerHealth Health => _services.GetRequiredService<NetTillerHealth>();

		public DeviceCredentials OtherCredentials { get; } = new() { Token = "other-token-fake" };

		public DeviceOperationSpec ReadSpec { get; } = new() { Name = "echo.get", Access = DeviceOperationAccess.Read, Summary = "echo get /a" };

		public DeviceOperationSpec WriteSpec { get; } = new() { Name = "echo.set", Access = DeviceOperationAccess.Write, Writes = [new() { Kind = WriteKind.Operation, Text = "echo set /a" }] };

		public DeviceOperationSpec ControlSpec { get; } = new() { Name = "echo.restart", Access = DeviceOperationAccess.Control, Writes = [new() { Kind = WriteKind.Operation, Text = "echo restart" }] };

		public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; } = static (scope, token) => scope.Connection<InMemoryEndpointConnection>().SendAsync("get /a", token);

		public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; } = static (scope, token) => scope.Connection<InMemoryEndpointConnection>().SendAsync("set /a", token);

		public DeviceEndpointRequest NewRequest(string host) => new()
		{
			Target = new DeviceTarget(host) { Credentials = new DeviceCredentials { Token = "token-fake" }, DeviceKey = host },
			Descriptor = _descriptor,
			Connect = _device.ConnectAsync,
		};

		public ValueTask LoseLeasesAsync() => ValueTask.CompletedTask;

		public void FailLeaseStore()
		{
		}

		public async ValueTask DisposeAsync()
		{
			Sinks.Dispose();
			await _services.DisposeAsync();
		}
	}
}
