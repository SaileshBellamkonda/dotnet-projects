// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Controls of the channel provider scenarios: each one runs against a provider that is broken in the way the scenario guards against, and must fail.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceChannelProviderContractNegativeTests
{
	internal enum Fault
	{
		ChangingCapabilities,
		SwallowsWrites,
		FailsAtTheEnd,
		NoHalfClose,
		IgnoresCancellation,
		IgnoresTheLimit,
		IgnoresTheBudget,
		AcceptsUnsupportedKinds,
		ThrowsOnDispose,
		HidesTheLoss,
		ReportsNoStatus,
		NoErrorStream,
	}

	[Theory]
	[InlineData("Capabilities_AreStableAcrossCalls", nameof(Fault.ChangingCapabilities))]
	[InlineData("Open_Command_ReturnsADuplexChannel", nameof(Fault.SwallowsWrites))]
	[InlineData("Read_AtTheRemoteEnd_ReturnsZero", nameof(Fault.FailsAtTheEnd))]
	[InlineData("CompleteWriting_HalfCloses_AndTheReaderStillReads", nameof(Fault.NoHalfClose))]
	[InlineData("Cancel_DuringARead_ReturnsWithinTheBound", nameof(Fault.IgnoresCancellation))]
	[InlineData("MaxBufferedBytes_Exceeded_ThrowsOutputLimitExceeded", nameof(Fault.IgnoresTheLimit))]
	[InlineData("Open_PastTheBudget_ThrowsDeviceBusy_BeforeTouchingTheNetwork", nameof(Fault.IgnoresTheBudget))]
	[InlineData("Open_UnsupportedKind_ThrowsUnsupported_WithoutNetworkAccess", nameof(Fault.AcceptsUnsupportedKinds))]
	[InlineData("Dispose_IsBoundedAndNeverThrows_AndFreesTheBudget", nameof(Fault.ThrowsOnDispose))]
	[InlineData("ConnectionLoss_FailsReadsAndWritesWithDeviceConnection", nameof(Fault.HidesTheLoss))]
	[InlineData("Command_Exit_ReportsStatusOrSignal", nameof(Fault.ReportsNoStatus))]
	[InlineData("ErrorStream_IsPresentOnlyForCommand", nameof(Fault.NoErrorStream))]
	public async Task AScenario_FailsOnTheProviderThatBreaksItsClause_AndNamesItself(string scenario, string fault)
	{
		// Arrange
		await using BrokenHarness harness = new(Enum.Parse<Fault>(fault));

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(
			() => DeviceChannelProviderContractScenarios.Find(scenario).RunAsync(harness, TestContext.Current.CancellationToken));

		// Assert
		Assert.StartsWith(scenario + ": ", violation.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void EveryScenario_HasAControl()
	{
		System.Reflection.MethodInfo method = typeof(DeviceChannelProviderContractNegativeTests).GetMethod(nameof(AScenario_FailsOnTheProviderThatBreaksItsClause_AndNamesItself))!;

		IEnumerable<string> covered = method.GetCustomAttributesData()
			.Where(static data => data.AttributeType == typeof(InlineDataAttribute))
			.Select(static data => (string)((IReadOnlyList<System.Reflection.CustomAttributeTypedArgument>)data.ConstructorArguments[0].Value!)[0].Value!);

		Assert.Equal(DeviceChannelProviderContractScenarios.All.Select(static entry => entry.Name), covered);
	}

	private sealed class BrokenHarness(Fault fault) : IDeviceChannelProviderContractHarness, IDeviceChannelProvider
	{
		private readonly InMemoryChannelHarness _inner = new();

		private int _reads;

		public DeviceChannelProviderContractCapabilities Capabilities => _inner.Capabilities;

		public IDeviceChannelProvider Provider => this;

		public long BytesSent => _inner.BytesSent;

		DeviceChannelCapabilities IDeviceChannelProvider.Capabilities => fault == Fault.ChangingCapabilities
			? _inner.Provider.Capabilities with { MaxConcurrentChannels = ++_reads }
			: _inner.Provider.Capabilities;

		public DeviceChannelRequest Request(DeviceChannelKind kind, DeviceChannelContractRemote remote) => _inner.Request(kind, remote);

		public ValueTask LoseConnectionAsync(CancellationToken cancellationToken = default) => _inner.LoseConnectionAsync(cancellationToken);

		public ValueTask DisposeAsync() => _inner.DisposeAsync();

		public async ValueTask<IDeviceChannel> OpenAsync(DeviceChannelRequest request, CancellationToken cancellationToken = default)
		{
			if (fault == Fault.IgnoresTheLimit)
			{
				request = request with { MaxBufferedBytes = null };
			}

			try
			{
				return new BrokenChannel(await _inner.Provider.OpenAsync(request, cancellationToken), fault);
			}
			catch (DeviceBusyException) when (fault == Fault.IgnoresTheBudget)
			{
				return new BrokenChannel(await new InMemoryChannelProvider().OpenAsync(request, cancellationToken), fault);
			}
			catch (DeviceUnsupportedException) when (fault == Fault.AcceptsUnsupportedKinds)
			{
				return new BrokenChannel(await new InMemoryChannelProvider().OpenAsync(request, cancellationToken), fault);
			}
		}
	}

	private sealed class BrokenChannel(IDeviceChannel inner, Fault fault) : IDeviceChannel
	{
		public DeviceChannelKind Kind => inner.Kind;

		public Stream Stream { get; } = new BrokenStream(inner.Stream, fault);

		public Stream? ErrorStream => fault == Fault.NoErrorStream ? null : inner.ErrorStream;

		public ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default) =>
			fault == Fault.NoHalfClose ? ValueTask.CompletedTask : inner.CompleteWritingAsync(cancellationToken);

		public ValueTask<DeviceChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default) =>
			fault == Fault.ReportsNoStatus ? ValueTask.FromResult(default(DeviceChannelExit)) : inner.WaitForExitAsync(cancellationToken);

		public async ValueTask DisposeAsync()
		{
			await inner.DisposeAsync();
			if (fault == Fault.ThrowsOnDispose)
			{
				throw new InvalidOperationException("A broken dispose.");
			}
		}
	}

	private sealed class BrokenStream(Stream inner, Fault fault) : Stream
	{
		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			try
			{
				int read = await inner.ReadAsync(buffer, fault == Fault.IgnoresCancellation ? CancellationToken.None : cancellationToken);
				return read == 0 && fault == Fault.FailsAtTheEnd ? throw new IOException("A broken end.") : read;
			}
			catch (DeviceConnectionException) when (fault == Fault.HidesTheLoss)
			{
				return 0;
			}
		}

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			fault == Fault.SwallowsWrites ? ValueTask.CompletedTask : inner.WriteAsync(buffer, cancellationToken);

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}
}
