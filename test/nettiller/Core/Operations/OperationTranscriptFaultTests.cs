// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental operation transcript

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// A transcript that cannot be kept: a lease does not go on without it, the failure text is fixed, and the end of a lease never fails or hangs because of the sink.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OperationTranscriptFaultTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceEndpointDescriptor Redacting { get; } = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, PayloadRedaction = true };

	/// <summary>
	/// Verifies that a sink that cannot open the transcript fails the open with the fixed message, and that the connection is closed and its slot given back.
	/// </summary>
	/// <param name="oneShot">Whether the call is a one-shot operation.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Open_WhenTheSinkCannotOpen_FailsAndReleasesTheDevice(bool oneShot)
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		bool fail = true;
		IDeviceOperationRunner runner = Build(rig, new CapturingTranscriptSink { OnOpen = () => fail ? throw new IOException("path-fake") : Task.CompletedTask });

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(
			async () =>
			{
				if (oneShot)
				{
					_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);
				}
				else
				{
					_ = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);
				}
			});
		fail = false;

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, failure.Message);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		Assert.Equal(0, rig.Device.RequestsSeen);
		await using DeviceEndpointLease next = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);
		Assert.Equal(2, rig.Device.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that a sink that fails while an operation records fails that operation and every later one on the lease with the fixed message, and that the connection of the lease is not pooled.
	/// </summary>
	[Fact]
	public async Task Run_WhenTheSinkFails_EndsTheLease()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		IDeviceOperationRunner runner = Build(rig, new CapturingTranscriptSink { OnAppend = static _ => throw new IOException("path-fake") });
		DeviceEndpointRequest request = rig.NewRequest() with { Reuse = true };
		DeviceEndpointLease lease = await runner.OpenEndpointAsync(request, Ct);

		// Act
		NetTillerException first = await Assert.ThrowsAsync<NetTillerException>(async () => await runner.RunAsync(lease, OperationRunnerRig.Read, static (scope, _) => Record(scope), Ct));
		NetTillerException second = await Assert.ThrowsAsync<NetTillerException>(async () => await runner.RunAsync(lease, OperationRunnerRig.Read, static (scope, _) => Record(scope), Ct));
		NetTillerException connection = Assert.Throws<NetTillerException>(() => lease.Connection<InMemoryEndpointConnection>());
		await lease.DisposeAsync();

		// Assert
		Assert.All(new[] { first, second, connection }, static failure => Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, failure.Message));
		Assert.DoesNotContain("path-fake", first.ToString(), StringComparison.Ordinal);
		await using DeviceEndpointLease next = await runner.OpenEndpointAsync(request, Ct);
		Assert.Equal(2, rig.Device.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that a failure of the transcript after a write was sent leaves the state of the device unknown.
	/// </summary>
	[Fact]
	public async Task Run_WhenTheSinkFailsAfterAWrite_SaysTheStateIsUnknown()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		IDeviceOperationRunner runner = Build(rig, new CapturingTranscriptSink { OnAppend = static _ => throw new IOException("path-fake") });

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(
			async () => await runner.RunAsync(
				rig.NewRequest(),
				OperationRunnerRig.Write,
				static (scope, _) =>
				{
					scope.NoteWriteSent();
					return Record(scope);
				},
				Ct));

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, failure.Message);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.False(failure.IsRetriable);
	}

	/// <summary>
	/// Verifies that a message recorded after the transcript failed throws at once, so that work that records as it goes stops.
	/// </summary>
	[Fact]
	public async Task Record_AfterTheSinkFailed_Throws()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		IDeviceOperationRunner runner = Build(rig, new CapturingTranscriptSink { OnAppend = static _ => throw new IOException("path-fake") });
		NetTillerException? seen = null;

		// Act
		_ = await Assert.ThrowsAsync<NetTillerException>(
			async () => await runner.RunAsync(
				rig.NewRequest(),
				OperationRunnerRig.Read,
				(scope, _) =>
				{
					// The sink fails at once, so the first message has failed when the second is recorded.
					scope.Transcript.Record(TranscriptDirection.Write, new OperationPayload(PayloadFormat.Text, "first"));
					seen = Assert.Throws<NetTillerException>(() => scope.Transcript.Record(TranscriptDirection.Read, new OperationPayload(PayloadFormat.Text, "second")));
					return ValueTask.FromResult(0);
				},
				Ct));

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, seen!.Message);
	}

	/// <summary>
	/// Verifies that a sink that does not answer is a failure after the close timeout, and that the lease still ends.
	/// </summary>
	[Fact]
	public async Task Run_WhenTheSinkHangs_FailsAfterTheCloseTimeout()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		TaskCompletionSource never = new();
		IDeviceOperationRunner runner = Build(rig, new CapturingTranscriptSink { OnAppend = _ => never.Task });
		DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await runner.RunAsync(lease, OperationRunnerRig.Read, static (scope, _) => Record(scope), Ct));
		await lease.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, failure.Message);
		never.SetResult();
	}

	/// <summary>
	/// Verifies that the end of a lease neither throws nor hangs when the sink fails or hangs while it closes, and that the slot of the device is free again.
	/// </summary>
	/// <param name="hangs">Whether the sink hangs instead of failing.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Dispose_WhenTheSinkCannotClose_StillEndsTheLease(bool hangs)
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = Redacting };
		TaskCompletionSource never = new();
		IDeviceOperationRunner runner = Build(rig, new CapturingTranscriptSink { OnDispose = () => hangs ? never.Task : throw new IOException("path-fake") });
		DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);

		// Act
		await lease.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		await using DeviceEndpointLease next = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);
		never.SetResult();
	}

	private static ValueTask<int> Record(DeviceOperationScope scope)
	{
		scope.Transcript.Record(TranscriptDirection.Write, new OperationPayload(PayloadFormat.Text, "request"));
		return ValueTask.FromResult(0);
	}

	private static IDeviceOperationRunner Build(OperationRunnerRig rig, CapturingTranscriptSink sink) =>
		rig.Build(
			services => services.AddSingleton<ISessionTranscriptSink>(sink),
			static options => options.SessionCloseTimeout = TimeSpan.FromMilliseconds(300)).GetRequiredService<IDeviceOperationRunner>();
}
