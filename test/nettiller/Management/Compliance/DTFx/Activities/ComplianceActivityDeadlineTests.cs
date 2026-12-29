// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.NetTiller.Core.State;
namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// The engine passes an activity no cancellation token. The listing has no device, so the device runner does not bound
/// it; the activity timeout of the domain has to.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceActivityDeadlineTests
{
	[Fact]
	public async Task ListDevicesAsync_OfASourceThatDoesNotAnswer_FailsAfterTheActivityTimeout()
	{
		HangingSource source = new();
		await using ComplianceActivityHost host = new([new("other")], services => services.AddSingleton<IDeviceInventorySource>(source));

		Task<ComplianceListDevicesActivityResultV1> listing = host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE));
		await source.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
		host.Time.Advance(new NetTillerActivityOptions().ActivityTimeout);

		(DurableTaskFailureException _, string code) = await ComplianceActivityHost.FailureOfAsync(() => listing);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}

	private sealed class HangingSource : IDeviceInventorySource
	{
		public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Name => ComplianceActivityHost.SOURCE;

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			_ = Entered.TrySetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			yield break;
		}
	}
}
