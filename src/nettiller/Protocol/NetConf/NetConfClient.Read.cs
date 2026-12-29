// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>The one-shot reads.</content>
internal sealed partial class NetConfClient
{
	/// <summary>Refuses a filter that is not acceptable before the device is contacted.</summary>
	/// <param name="filter">The filter.</param>
	internal void Check(NetConfFilter? filter) => filter?.Validate(Options.MaxMessageBytes);

	/// <summary>Checks an edit before the device is contacted.</summary>
	internal NetConfEdit Prepare(NetConfEditRequest request) => NetConfEditBuilder.Prepare(request, Options.MaxMessageBytes);

	/// <inheritdoc/>
	public Task<NetConfResult> GetAsync(DeviceTarget target, NetConfFilter? filter = null, CancellationToken cancellationToken = default)
	{
		Check(filter);
		return RunAsync(target, NetConfOperations.Get(filter), (session, token) => session.GetAsync(filter, token), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<NetConfResult> GetConfigAsync(DeviceTarget target, NetConfDatastore source, NetConfFilter? filter = null, CancellationToken cancellationToken = default)
	{
		Check(filter);
		return RunAsync(target, NetConfOperations.GetConfig(source, filter), (session, token) => session.GetConfigAsync(source, filter, token), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<NetConfCapabilities> GetCapabilitiesAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
		RunAsync(target, NetConfOperations.Capabilities(), static (session, _) => Task.FromResult(session.Capabilities), cancellationToken);

	// One operation on a session of the pool, or on a new one that goes to the pool when the operation succeeds.
	private async Task<T> RunAsync<T>(DeviceTarget target, DeviceOperationSpec spec, Func<NetConfSession, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
	{
		DeviceOperationOutcome<T> outcome = await Runner.RunAsync(
			CreateEndpointRequest(target) with { Reuse = true, IdleTimeout = Options.SessionIdleTimeout },
			spec,
			async (scope, token) =>
			{
				using NetConfTranscriptRecorder.Recording recording = NetConfTranscriptRecorder.Use(scope);
				return await work(scope.Connection<NetConfConnection>().Session, token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);

		return outcome.Value!;
	}
}
