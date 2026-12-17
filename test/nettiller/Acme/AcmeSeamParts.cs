// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The things that the Acme package supplies to the seams of NetTiller.Core, in pairs: two of each, because a verb that selects or adds an item is checked with two different items.
/// </summary>
/// <remarks>
/// Each part does nothing that a scenario of the package would run: the scenarios read what the verbs record and register, and what the container serves for the seam, and they never call a part.
/// </remarks>
internal static class AcmeSeamParts
{
	/// <summary>The facility that the Acme capability providers create for a lease.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Only the type is named, as the type argument of the capability providers.")]
	internal sealed class AcmeFacility;

	/// <summary>The session factory of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeSessionFactory : IDeviceSessionFactory
	{
		/// <inheritdoc/>
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The second session factory of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherSessionFactory : IDeviceSessionFactory
	{
		/// <inheritdoc/>
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The connect retry policy of the Acme package; it never repeats a connect.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeRetryPolicy : IConnectRetryPolicy
	{
		/// <inheritdoc/>
		public int MaxAttempts => 1;

		/// <inheritdoc/>
		public bool IsTransient(Exception exception) => false;

		/// <inheritdoc/>
		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}

	/// <summary>The second connect retry policy of the Acme package; it repeats a connect once.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherRetryPolicy : IConnectRetryPolicy
	{
		/// <inheritdoc/>
		public int MaxAttempts => 2;

		/// <inheritdoc/>
		public bool IsTransient(Exception exception) => true;

		/// <inheritdoc/>
		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}

	/// <summary>The credential provider of the Acme package; it knows no credentials.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeCredentialProvider : IDeviceCredentialProvider
	{
		/// <inheritdoc/>
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) => ValueTask.FromResult<DeviceCredentials?>(null);
	}

	/// <summary>The second credential provider of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherCredentialProvider : IDeviceCredentialProvider
	{
		/// <inheritdoc/>
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) => ValueTask.FromResult<DeviceCredentials?>(null);
	}

	/// <summary>The device type detector of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeDetector : IDeviceTypeDetector
	{
		/// <inheritdoc/>
		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The second device type detector of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherDetector : IDeviceTypeDetector
	{
		/// <inheritdoc/>
		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The lease coordinator of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeLeaseCoordinator : IDeviceLeaseCoordinator
	{
		/// <inheritdoc/>
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The second lease coordinator of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherLeaseCoordinator : IDeviceLeaseCoordinator
	{
		/// <inheritdoc/>
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The lease store of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeLeaseStore : IDeviceLeaseStore
	{
		/// <inheritdoc/>
		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		/// <inheritdoc/>
		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		/// <inheritdoc/>
		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The second lease store of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherLeaseStore : IDeviceLeaseStore
	{
		/// <inheritdoc/>
		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		/// <inheritdoc/>
		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		/// <inheritdoc/>
		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The transport factory that the Acme custom protocol is opened with.</summary>
	/// <param name="name">The name of the protocol, which is the name of the factory.</param>
	internal sealed class AcmeTransportFactory(string name) : IDeviceTransportFactory
	{
		/// <inheritdoc/>
		public string Name { get; } = name;

		/// <inheritdoc/>
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The transcript sink of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeTranscriptSink : ISessionTranscriptSink
	{
		/// <inheritdoc/>
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The second transcript sink of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherTranscriptSink : ISessionTranscriptSink
	{
		/// <inheritdoc/>
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The capability provider of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeCapabilityProvider : IDeviceCapabilityProvider<AcmeFacility>
	{
		/// <inheritdoc/>
		public ValueTask<AcmeFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<AcmeFacility?>(null);
	}

	/// <summary>The second capability provider of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherCapabilityProvider : IDeviceCapabilityProvider<AcmeFacility>
	{
		/// <inheritdoc/>
		public ValueTask<AcmeFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<AcmeFacility?>(null);
	}

	/// <summary>The failure classifier of the Acme package; it leaves every failure to the next classifier.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeFailureClassifier : IFailureClassifier
	{
		/// <inheritdoc/>
		public FailureClassification? Classify(Exception exception) => null;
	}

	/// <summary>The second failure classifier of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherFailureClassifier : IFailureClassifier
	{
		/// <inheritdoc/>
		public FailureClassification? Classify(Exception exception) => null;
	}

	/// <summary>The structured output parser of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeStructuredParser : IStructuredOutputParser
	{
		/// <inheritdoc/>
		public string Name => "acme-parser";

		/// <inheritdoc/>
		public int Priority => 0;

		/// <inheritdoc/>
		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The second structured output parser of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherStructuredParser : IStructuredOutputParser
	{
		/// <inheritdoc/>
		public string Name => "acme-other-parser";

		/// <inheritdoc/>
		public int Priority => 0;

		/// <inheritdoc/>
		public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>The state source of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeStateSource : IStateSource
	{
		/// <inheritdoc/>
		public string Name => "acme-state";
	}

	/// <summary>The second state source of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherStateSource : IStateSource
	{
		/// <inheritdoc/>
		public string Name => "acme-other-state";
	}

	/// <summary>The inventory source of the Acme package; it lists nothing.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeInventorySource : IDeviceInventorySource
	{
		/// <inheritdoc/>
		public string Name => "acme-inventory";

		/// <inheritdoc/>
		public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
	}

	/// <summary>The second inventory source of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherInventorySource : IDeviceInventorySource
	{
		/// <inheritdoc/>
		public string Name => "acme-other-inventory";

		/// <inheritdoc/>
		public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
	}

	/// <summary>The secret decoder of the Acme package; it knows no reference.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeSecretDecoder : ISecretDecoder
	{
		/// <inheritdoc/>
		public string Scheme => "acme";

		/// <inheritdoc/>
		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
	}

	/// <summary>The second secret decoder of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherSecretDecoder : ISecretDecoder
	{
		/// <inheritdoc/>
		public string Scheme => "acme-other";

		/// <inheritdoc/>
		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
	}

	/// <summary>The session write gate of the Acme package; it allows every write.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeWriteGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	/// <summary>The second session write gate of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherWriteGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	/// <summary>The connection guard of the Acme package; it allows every attempt.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeConnectionGuard : IConnectionGuard
	{
		/// <inheritdoc/>
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		/// <inheritdoc/>
		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	/// <summary>The second connection guard of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherConnectionGuard : IConnectionGuard
	{
		/// <inheritdoc/>
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		/// <inheritdoc/>
		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	/// <summary>The approval hook of the Acme package; it approves every operation.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeApprovalHook : IApprovalHook
	{
		/// <inheritdoc/>
		public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken) => throw new NotSupportedException();
	}

	/// <summary>The second approval hook of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherApprovalHook : IApprovalHook
	{
		/// <inheritdoc/>
		public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken) => throw new NotSupportedException();
	}

	/// <summary>The contract of the transport decorators of the Acme package: the transport-decorator seam has a scope builder and no decorator contract in NetTiller.Core, so the package supplies its own.</summary>
	internal interface IAcmeDecorator;

	/// <summary>The transport decorator of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeDecorator : IAcmeDecorator;

	/// <summary>The second transport decorator of the Acme package.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class AcmeOtherDecorator : IAcmeDecorator;
}
