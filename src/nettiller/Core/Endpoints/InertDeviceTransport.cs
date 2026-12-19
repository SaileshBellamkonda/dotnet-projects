// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// The transport of an endpoint lease whose package opens its own connection: there is no shell, so it reads nothing and refuses a write. A capability provider that needs a real transport declines it.
/// </summary>
internal sealed class InertDeviceTransport : IDeviceTransport
{
	internal const string WRITE_MESSAGE = "The connection of this endpoint has no shell, so nothing can be written to it.";

	private InertDeviceTransport()
	{
	}

	internal static InertDeviceTransport Instance { get; } = new();

	/// <inheritdoc/>
	public bool IsAlive => false;

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.FromException(new DeviceUnsupportedException(WRITE_MESSAGE));

	/// <inheritdoc/>
	public string ReadAvailable() => string.Empty;

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
		cancellationToken.IsCancellationRequested ? ValueTask.FromCanceled<bool>(cancellationToken) : ValueTask.FromResult(false);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
