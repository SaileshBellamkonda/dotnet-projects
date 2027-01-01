// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the resolved endpoint is experimental; NetTiller.Core implements it

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The <see cref="IDeviceOperationRunner"/> of one credential domain: the governance of the command-line client for typed operations, over the endpoint leases that its opener hands out.
/// </summary>
/// <remarks>
/// It asks the same command policies, approval hooks, write gates, connection guards and audit sinks as the client, through the same code, and runs the same operation pipeline: the telemetry filter, then the audit filter, the approval
/// filter and the registered filters. It owns the opener, and so the pooled endpoint connections. While the output of the container is redacted it opens only an endpoint whose protocol redacts typed payloads.
/// </remarks>
internal sealed partial class DeviceOperationRunner : IDeviceOperationRunner, IDisposable, IAsyncDisposable
{
	private readonly EndpointLeaseOpener _opener;

	private readonly IReadOnlyList<IPayloadRedactor> _redactors;

	private readonly Func<IPayloadRedactor> _defaultRedactor;

	private readonly bool _redactsOutput;

	private readonly OperationTranscripts? _transcripts;

	private readonly OperationPipeline _pipeline;

	private readonly NetTillerTelemetry _telemetry;

	private readonly AuditOperationFilter? _audit;

	private readonly bool _approvalAvailable;

	private readonly IReadOnlyList<ICommandPolicy> _commandPolicies;

	private readonly ISessionWriteGate? _writeGate;

	private readonly IActorProvider? _actorProvider;

	private readonly IFailureClassifier? _failureClassifier;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger _logger;

	/// <summary>Creates the runner.</summary>
	/// <param name="opener">The opener of the domain, which the runner disposes.</param>
	/// <param name="telemetry">The telemetry of the container.</param>
	/// <param name="timeProvider">The clock.</param>
	/// <param name="filters">The operation filters, in the order the client runs them; the telemetry filter is put in front of them.</param>
	/// <param name="commandPolicies">The command policies.</param>
	/// <param name="writeGate">The write gate, already bounded by the time limit of a governance call.</param>
	/// <param name="actorProvider">The provider of the actor, asked when neither the target nor the ambient scope names one.</param>
	/// <param name="failureClassifier">The classifier of failures that are not NetTiller failures.</param>
	/// <param name="redactors">The payload redactors that were registered, in the order of registration.</param>
	/// <param name="defaultRedactor">The redactor of a protocol that none of <paramref name="redactors"/> handles.</param>
	/// <param name="redactsOutput">Whether the output of the container is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>).</param>
	/// <param name="transcripts">The transcripts of the leases, or <see langword="null"/> when nothing records them.</param>
	/// <param name="logger">The logger.</param>
	internal DeviceOperationRunner(
		EndpointLeaseOpener opener,
		NetTillerTelemetry telemetry,
		TimeProvider timeProvider,
		IEnumerable<INetTillerOperationFilter> filters,
		IEnumerable<ICommandPolicy> commandPolicies,
		ISessionWriteGate? writeGate,
		IActorProvider? actorProvider,
		IFailureClassifier? failureClassifier,
		IEnumerable<IPayloadRedactor> redactors,
		Func<IPayloadRedactor> defaultRedactor,
		bool redactsOutput,
		OperationTranscripts? transcripts,
		ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(opener);
		ArgumentNullException.ThrowIfNull(telemetry);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(filters);
		ArgumentNullException.ThrowIfNull(commandPolicies);
		ArgumentNullException.ThrowIfNull(redactors);
		ArgumentNullException.ThrowIfNull(defaultRedactor);

		_opener = opener;
		_telemetry = telemetry;
		_timeProvider = timeProvider;
		_commandPolicies = [.. commandPolicies];
		_writeGate = writeGate;
		_actorProvider = actorProvider;
		_failureClassifier = failureClassifier;
		_redactors = [.. redactors];
		_defaultRedactor = defaultRedactor;
		_redactsOutput = redactsOutput;
		_transcripts = transcripts;
		_logger = logger ?? NullLogger.Instance;

		INetTillerOperationFilter[] chain = [.. filters];
		_audit = chain.OfType<AuditOperationFilter>().FirstOrDefault();
		_approvalAvailable = chain.OfType<ApprovalOperationFilter>().Any();
		_pipeline = new OperationPipeline([new TelemetryOperationFilter(telemetry, logger, failureClassifier), .. chain]);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _opener.DisposeAsync();

	/// <inheritdoc/>
	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "A container that is disposed synchronously has only this member to call; the wait runs on the thread pool, so no context can be blocked.")]
	public void Dispose() => Task.Run(() => DisposeAsync().AsTask()).GetAwaiter().GetResult();

	// The context of an operation on an open lease, whose span and masking are those of the lease.
	private DeviceOperationContext CreateContext(DeviceEndpointLease lease, DeviceOperationSpec spec)
	{
		DeviceOperationContext context = CreateContext(lease.Endpoint, lease.TelemetryName, lease.NetworkTransport, lease.TargetActor, spec);
		context.EndpointSessionId = lease.SessionId;
		context.FailureSecrets = _opener.SecretsOf(lease.Credentials);
		return context;
	}

	// The context of one typed operation; the actor resolves as the client resolves it: the target, then the ambient scope, then the provider.
	private DeviceOperationContext CreateContext(ResolvedEndpoint endpoint, string? telemetryName, EndpointNetworkTransport networkTransport, OperationActor? targetActor, DeviceOperationSpec spec) =>
		new(DeviceOperationKind.Management, endpoint.Host, endpoint.Port, endpoint.DeviceType, endpoint.Identity, endpoint.DeviceKey, endpoint.CredentialDomain, endpoint.Protocol, spec.ItemCount, ActorResolver.Resolve(targetActor, _actorProvider))
		{
			OperationName = spec.Name,
			Access = spec.Access,
			Protocol = endpoint.Protocol,
			TelemetryName = telemetryName,
			NetworkTransport = networkTransport,
			IsDryRun = spec.DryRun,
		};
}
