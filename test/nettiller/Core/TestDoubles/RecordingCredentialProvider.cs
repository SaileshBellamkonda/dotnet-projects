// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="IDeviceCredentialProvider"/> that returns fixed credentials and records the targets it was asked about.
/// </summary>
/// <param name="credentials">The credentials to return, or <see langword="null"/> to fall back to the options.</param>
internal sealed class RecordingCredentialProvider(DeviceCredentials? credentials) : IDeviceCredentialProvider
{
	private readonly List<DeviceTarget> _requests = [];

	/// <summary>Gets the targets the provider was asked about, in order.</summary>
	public IReadOnlyList<DeviceTarget> Requests => _requests;

	/// <inheritdoc/>
	public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		_requests.Add(target);
		return ValueTask.FromResult(credentials);
	}
}
