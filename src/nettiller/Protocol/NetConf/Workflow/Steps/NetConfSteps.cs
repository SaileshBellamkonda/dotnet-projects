// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// The implementation of <see cref="INetConfSteps"/> over the step runner and the client of the protocol package.
/// </summary>
internal sealed partial class NetConfSteps : INetConfSteps
{
	private const string FILTER_REFUSED = "The filter is not one or more well-formed elements within the limit, without a document type declaration.";

	private const string CLIENT_REFUSED = "The NETCONF client refused the request: check the configuration, the datastore, the timeout and the persist id.";

	private const string OUTPUT_TOO_LARGE = "The answer of the device is longer than the largest output that a step returns (NetTillerStepOptions.MaxOutputLength).";

	private static readonly DeviceStepRunOptions _reads = new() { ChangesDevice = false };

	private static readonly DeviceStepRunOptions _writes = new() { ChangesDevice = true };

	private static readonly DeviceStepRunOptions _commits = new() { ChangesDevice = true, CommitRequested = true };

	private readonly DeviceStepContext _context;

	private readonly INetConfClient _client;

	internal NetConfSteps(DeviceStepContext context, INetConfClient client)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(client);

		_context = context;
		_client = client;
	}

	private static void Refuse(DeviceStepRunner runner, string step, DeviceTarget target, string? problem)
	{
		if (problem is not null)
		{
			throw runner.CreateFailure(step, target, DeviceErrorCodes.UNSUPPORTED, problem, deviceMayHaveChanged: false);
		}
	}

	// The client checks before it connects and raises ArgumentException for what it cannot send; NetTiller does not map it, so it would be reported as an unclassified, retriable failure.
	private static async Task<T> Guard<T>(DeviceStepRunner runner, string step, DeviceTarget target, Func<Task<T>> call)
	{
		try
		{
			return await call().ConfigureAwait(false);
		}
		catch (ArgumentException)
		{
			throw runner.CreateFailure(step, target, DeviceErrorCodes.UNSUPPORTED, CLIENT_REFUSED, deviceMayHaveChanged: false);
		}
	}
}
