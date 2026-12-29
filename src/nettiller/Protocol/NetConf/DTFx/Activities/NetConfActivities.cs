// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// The implementation of <see cref="INetConfActivities"/> over the activity runner and the client of the protocol package.
/// </summary>
internal sealed partial class NetConfActivities : INetConfActivities
{
	private const string FILTER_REFUSED = "The filter is not one or more well-formed elements within the limit, without a document type declaration.";

	private const string CLIENT_REFUSED = "The NETCONF client refused the request: check the configuration, the datastore, the timeout and the persist id.";

	private const string OUTPUT_TOO_LARGE = "The answer of the device is longer than the largest output that an activity returns (NetTillerActivityOptions.MaxOutputLength).";

	private static readonly DeviceActivityRunOptions _reads = new() { ChangesDevice = false };

	private static readonly DeviceActivityRunOptions _writes = new() { ChangesDevice = true };

	private static readonly DeviceActivityRunOptions _commits = new() { ChangesDevice = true, CommitRequested = true };

	private readonly DeviceActivityContext _context;

	private readonly INetConfClient _client;

	internal NetConfActivities(DeviceActivityContext context, INetConfClient client)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(client);

		_context = context;
		_client = client;
	}

	private static void Refuse(DeviceActivityRunner runner, string activity, DeviceTarget target, string? problem)
	{
		if (problem is not null)
		{
			throw runner.CreateFailure(activity, target, DeviceErrorCodes.UNSUPPORTED, problem, deviceMayHaveChanged: false);
		}
	}

	// The client checks before it connects and raises ArgumentException for what it cannot send; NetTiller does not map it, so it would be reported as an unclassified, retriable failure.
	private static async Task<T> Guard<T>(DeviceActivityRunner runner, string activity, DeviceTarget target, Func<Task<T>> call)
	{
		try
		{
			return await call().ConfigureAwait(false);
		}
		catch (ArgumentException)
		{
			throw runner.CreateFailure(activity, target, DeviceErrorCodes.UNSUPPORTED, CLIENT_REFUSED, deviceMayHaveChanged: false);
		}
	}
}
