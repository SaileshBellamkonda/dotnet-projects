// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Runs a file transfer the way the client does, over a scripted session: the plan from the pre-flight, then the service.
/// </summary>
internal static class FileTransferRig
{
	/// <summary>Builds the plan of a request for a device type over the SSH protocol, as the client does before it takes a lease.</summary>
	/// <param name="request">The request.</param>
	/// <param name="deviceType">The registered device type.</param>
	/// <param name="root">The transfer root, or <see langword="null"/> for none.</param>
	/// <returns>The plan.</returns>
	public static FileTransferPlan PlanFor(FileTransferRequest request, string deviceType, string? root) => PlanFor(request, deviceType, root, TransportDescriptor.ForSshLike());

	/// <summary>Builds the plan of a request for a device type, as the client does before it takes a lease.</summary>
	/// <param name="request">The request.</param>
	/// <param name="deviceType">The registered device type.</param>
	/// <param name="root">The transfer root, or <see langword="null"/> for none.</param>
	/// <param name="protocol">The description of the session protocol of the credential domain.</param>
	/// <returns>The plan.</returns>
	public static FileTransferPlan PlanFor(FileTransferRequest request, string deviceType, string? root, TransportDescriptor protocol)
	{
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		return PlanFor(request, deviceType, driver.Platform, AllDrivers.Registry, root, protocol);
	}

	/// <summary>Builds the plan of a request for a device type whose descriptor and registry the caller supplies, over the SSH protocol, as the client does before it takes a lease.</summary>
	/// <param name="request">The request.</param>
	/// <param name="deviceType">The device type the call was resolved to.</param>
	/// <param name="descriptor">The descriptor of the platform of the device.</param>
	/// <param name="registry">The registry that holds the command sets.</param>
	/// <param name="root">The transfer root, or <see langword="null"/> for none.</param>
	/// <returns>The plan.</returns>
	public static FileTransferPlan PlanFor(FileTransferRequest request, string deviceType, PlatformDescriptor descriptor, DeviceDriverRegistry registry, string? root) =>
		PlanFor(request, deviceType, descriptor, registry, root, TransportDescriptor.ForSshLike());

	/// <summary>Builds the plan of a request for a device type whose descriptor and registry the caller supplies, as the client does before it takes a lease.</summary>
	/// <param name="request">The request.</param>
	/// <param name="deviceType">The device type the call was resolved to.</param>
	/// <param name="descriptor">The descriptor of the platform of the device.</param>
	/// <param name="registry">The registry that holds the command sets.</param>
	/// <param name="root">The transfer root, or <see langword="null"/> for none.</param>
	/// <param name="protocol">The description of the session protocol of the credential domain.</param>
	/// <returns>The plan.</returns>
	public static FileTransferPlan PlanFor(
		FileTransferRequest request,
		string deviceType,
		PlatformDescriptor descriptor,
		DeviceDriverRegistry registry,
		string? root,
		TransportDescriptor protocol)
	{
		ResolvedDevice device = new("device.example.com", 22, deviceType, protocol, null, "device.example.com:22");
		return FileTransferPlan.Create(request, device, descriptor, registry, root);
	}

	/// <summary>Builds the plan and runs it on an open session.</summary>
	/// <param name="session">The open session of the device.</param>
	/// <param name="provider">The file channel.</param>
	/// <param name="request">The request.</param>
	/// <param name="root">The transfer root, or <see langword="null"/> for none.</param>
	/// <param name="environment">The clock, the limits and the logger, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the transfer.</returns>
	public static async Task<FileTransferResult> RunAsync(
		DeviceSession session,
		IFileTransferProvider provider,
		FileTransferRequest request,
		string? root,
		FileTransferEnvironment? environment,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		FileTransferPlan plan = PlanFor(request, session.DeviceType, root);
		return await FileTransferService.TransferAsync(session, provider, plan, environment ?? FileTransferEnvironment.Default, cancellationToken);
	}

	/// <summary>Builds the plan and runs it on an open session with the default environment.</summary>
	/// <param name="session">The open session of the device.</param>
	/// <param name="provider">The file channel.</param>
	/// <param name="request">The request.</param>
	/// <param name="root">The transfer root, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the transfer.</returns>
	public static Task<FileTransferResult> RunAsync(DeviceSession session, IFileTransferProvider provider, FileTransferRequest request, string? root, CancellationToken cancellationToken) =>
		RunAsync(session, provider, request, root, null, cancellationToken);

	/// <summary>Runs a transfer with a command set that is not in the registry (a probe), on an open session.</summary>
	/// <param name="session">The open session of the device.</param>
	/// <param name="provider">The file channel.</param>
	/// <param name="commandSet">The command set.</param>
	/// <param name="request">The request.</param>
	/// <param name="environment">The clock, the limits and the logger.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the transfer.</returns>
	public static async Task<FileTransferResult> RunWithCommandSetAsync(
		DeviceSession session,
		IFileTransferProvider provider,
		FileTransferCommandSet commandSet,
		FileTransferRequest request,
		FileTransferEnvironment environment,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		ResolvedDevice device = new("device.example.com", 22, session.DeviceType, TransportDescriptor.ForSshLike(), null, "device.example.com:22");
		FileTransferPlan plan = FileTransferPlan.ForCommandSet(request, device, commandSet, needsOwnConnection: false, fileTransferRoot: null);
		return await FileTransferService.TransferAsync(session, provider, plan, environment, cancellationToken);
	}

	/// <summary>Builds an environment that never reads the system clock, so no test waits for real.</summary>
	/// <param name="clock">The clock, or <see langword="null"/> for a new one that is never advanced.</param>
	/// <param name="transferTimeout">The time limit of the transfer, or <see langword="null"/> for the default.</param>
	/// <param name="logger">The logger, or <see langword="null"/> for none.</param>
	/// <returns>The environment, with the staging token fixed to <c>t0k</c>.</returns>
	public static FileTransferEnvironment NewEnvironment(ManualTimeProvider? clock = null, TimeSpan? transferTimeout = null, ILogger? logger = null) =>
		new()
		{
			Time = clock ?? new ManualTimeProvider(),
			TransferTimeout = transferTimeout ?? NetTillerOptions.DefaultFileTransferTimeout,
			NewStagingToken = static () => "t0k",
			Logger = logger,
		};
}
