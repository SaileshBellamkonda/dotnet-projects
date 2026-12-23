// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Workflow.Store.Internal;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// What the store sends when the outcome of a write is unknown: the connection failed while a routine ran, so the write may
/// have committed, and its signals, which are only sent after the call returns, would otherwise be lost without a trace.
/// </summary>
/// <remarks>
/// The database is a data source that nothing listens behind, so that every call fails with a connection error, which is
/// what a call whose reply is lost raises. The exception the store throws is the one it threw before.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlUnknownOutcomeTests : IAsyncLifetime
{
	private const string HUB = "unknown-outcome";

	private const string INSTANCE = "instance-1";

	private readonly NpgsqlDataSource _dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d;Timeout=5;Pooling=false");

	private readonly RecordingTransport _transport = new();

	private PostgreSqlWorkflowStore _store = null!;

	/// <inheritdoc/>
	public ValueTask InitializeAsync()
	{
		_store = new PostgreSqlWorkflowStore(_dataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = HUB, EnableListenNotify = false }), NullLogger<PostgreSqlWorkflowStore>.Instance)
		{
			SignalTransport = _transport,
		};
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.DisposeAsync().ConfigureAwait(false);
		await _dataSource.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	/// <summary>Verifies, for each write, that a call that fails without an answer from the server queues the work signal of its targets and a change signal the feed cannot read, and throws what it threw before.</summary>
	/// <param name="write">The write.</param>
	/// <param name="targets">How many instances the write made work for: the work-available signals expected.</param>
	/// <returns>A task that completes when the checks have run.</returns>
	[Theory]
	[InlineData("create", 1)]
	[InlineData("checkpoint", 1)]
	[InlineData("complete-step", 1)]
	[InlineData("abandon-step", 0)]
	[InlineData("abandon-step-delayed", 0)]
	[InlineData("claim-step", 0)]
	[InlineData("send", 1)]
	[InlineData("resolve-approval", 1)]
	public async Task AWrite_WhoseCallFailsWithoutAnAnswer_SendsAResyncAndItsWorkSignals(string write, int targets)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => Write(write, ct)).ConfigureAwait(true);

		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);
		List<(string Channel, string Payload)> expected = [];
		if (targets > 0)
		{
			expected.Add((ChannelOf($"{HUB}:workflow"), targets == 1 && write == "complete-step" ? "response-target" : INSTANCE));
		}

		expected.Add((ChangeNotifications.ComputeChannelName(HUB), SignalSender.RESYNC_PAYLOAD));
		Assert.Equal(expected, _transport.Flattened);
	}

	/// <summary>Verifies that a write that finishes after the store was disposed leaves no sender behind: it would never be disposed.</summary>
	/// <returns>A task that completes when the checks have run.</returns>
	[Fact]
	public async Task AWriteThatEndsAfterDisposal_QueuesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await _store.DisposeAsync().ConfigureAwait(true);

		_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => Write("create", ct)).ConfigureAwait(true);

		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);
		Assert.Empty(_transport.Flattened);
		Assert.Equal(0, _transport.Attempts);
	}

	private IWorkflowStore Store => _store;

	private Task Write(string write, CancellationToken ct) => write switch
	{
		"create" => Store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = INSTANCE,
				ExecutionId = "execution",
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "Unknown",
				Version = "1.0",
				StartMessagePayload = "{}",
				DedupeStatuses = [],
			},
			ct),
		"checkpoint" => Store.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = INSTANCE,
				ExecutionId = "execution",
				ExecutionCreatedAt = DateTime.UtcNow,
				LockToken = Guid.NewGuid().ToString(),
				NewHistoryEvents = [],
				ConsumedMessageIds = [],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = [],
			},
			ct),
		"complete-step" => Store.CompleteStepAsync(
			new StepCompletion
			{
				MessageId = Guid.NewGuid().ToString(),
				LockToken = Guid.NewGuid().ToString(),
				Response = new WorkflowOutboundMessage { TargetInstanceId = "response-target", Payload = "{}" },
			},
			ct),
		"abandon-step" => Store.AbandonStepAsync(Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), ct),
		"abandon-step-delayed" => Store.AbandonStepAsync(Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), TimeSpan.FromSeconds(1), ct),
		"claim-step" => Store.TryClaimStepAsync(TimeSpan.Zero, ct),
		"send" => Store.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = INSTANCE, Payload = "{}" }], ct),
		"resolve-approval" => ((IWorkflowApprovalStore)_store).ResolveApprovalAsync(
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = "approval",
				Result = new ApprovalResult(ApprovalDecision.Approve),
				DecidedBy = "tester",
				Message = new WorkflowOutboundMessage { TargetInstanceId = INSTANCE, Payload = "{}" },
			},
			ct),
		_ => throw new ArgumentOutOfRangeException(nameof(write)),
	};

	[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms", Justification = "The channel name is an MD5 hash by definition of the schema.")]
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "PostgreSQL's md5 returns lowercase hexadecimal.")]
	private static string ChannelOf(string hubAndPool)
		=> "workflow_" + Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(hubAndPool))).ToLowerInvariant();

	private sealed class RecordingTransport : ISignalTransport
	{
		private readonly Lock _gate = new();

		private readonly List<(string Channel, string Payload)> _sent = [];

		private int _attempts;

		internal int Attempts => Volatile.Read(ref _attempts);

		internal IReadOnlyList<(string Channel, string Payload)> Flattened
		{
			get
			{
				lock (_gate)
				{
					return [.. _sent];
				}
			}
		}

		public Task SendAsync(IReadOnlyList<(string Channel, string Payload)> signals, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _attempts);
			lock (_gate)
			{
				_sent.AddRange(signals);
			}

			return Task.CompletedTask;
		}
	}
}
