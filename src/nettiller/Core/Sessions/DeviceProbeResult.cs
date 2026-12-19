// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The outcome of a connectivity probe.
/// </summary>
/// <remarks>
/// <para>
/// Returned by <see cref="INetTillerClient.TestConnectionAsync"/>. A probe connects, authenticates, and reads the prompt without sending a command. Connection,
/// authentication, host-key, timeout, busy, read, prompt, and mode failures are reported as data (<see cref="Connected"/> is <see langword="false"/> and
/// <see cref="Error"/> and <see cref="ErrorKind"/> are set) instead of being thrown, so a caller can check reachability without exception handling; a cancellation and
/// other failures still throw.
/// </para>
/// <para>
/// <see cref="Error"/> holds no secret: it is the message of a NetTiller exception or, for any other failure, only the exception type name. <see cref="HostKeyName"/> and
/// <see cref="HostKeyFingerprintSha256"/> describe the key the server presented (on a host-key rejection, the key that was refused) and are public information.
/// </para>
/// </remarks>
public sealed record DeviceProbeResult
{
	/// <summary>Gets whether the device was reached, authenticated, and prompted.</summary>
	/// <value><see langword="true"/> on success.</value>
	public bool Connected { get; init; }

	/// <summary>Gets the host that was probed.</summary>
	/// <value>A host name or address.</value>
	public required string Host { get; init; }

	/// <summary>Gets the port that was probed.</summary>
	/// <value>A TCP port.</value>
	public int Port { get; init; }

	/// <summary>Gets the device type used.</summary>
	/// <value>A device type, or <see langword="null"/>.</value>
	public string? DeviceType { get; init; }

	/// <summary>Gets the detected device prompt.</summary>
	/// <value>The prompt, or <see langword="null"/>.</value>
	public string? Prompt { get; init; }

	/// <summary>Gets the key of the endpoint protocol that was probed, or <see langword="null"/> for a command-line connection.</summary>
	[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
	public string? Protocol { get; init; }

	/// <summary>Gets the SSH server identification string.</summary>
	/// <value>A version string, or <see langword="null"/>.</value>
	public string? ServerVersion { get; init; }

	/// <summary>Gets the host key algorithm name the server presented.</summary>
	/// <value>An algorithm name, or <see langword="null"/>.</value>
	public string? HostKeyName { get; init; }

	/// <summary>Gets the SHA-256 fingerprint of the presented host key.</summary>
	/// <value>An unpadded base64 fingerprint, or <see langword="null"/>.</value>
	public string? HostKeyFingerprintSha256 { get; init; }

	/// <summary>Gets the failure reason when <see cref="Connected"/> is <see langword="false"/>.</summary>
	/// <value>A message with no secrets, or <see langword="null"/>.</value>
	public string? Error { get; init; }

	/// <summary>Gets the machine-readable failure category when the probe failed.</summary>
	/// <value>The exception type name of the mapped failure (for example <c>DeviceAuthenticationException</c>), or <see langword="null"/>.</value>
	public string? ErrorKind { get; init; }

	/// <summary>Gets the wall-clock time the probe took.</summary>
	/// <value>A <see cref="TimeSpan"/>.</value>
	public TimeSpan Duration { get; init; }

	// The result of a connection test that failed: the failure as data, with a message that holds no secret.
	internal static DeviceProbeResult Failed(Exception failure, string host, int port, string deviceType, TimeSpan duration, Func<SecretMasker>? secrets = null)
	{
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.DescribeMasked(failure, classifier: null, secrets is null ? null : text => secrets().Mask(text));
		DeviceHostKeyException? hostKey = failure as DeviceHostKeyException;
		return new DeviceProbeResult
		{
			Connected = false,
			Host = host,
			Port = port,
			DeviceType = deviceType,
			HostKeyName = hostKey?.HostKeyName,
			HostKeyFingerprintSha256 = hostKey?.PresentedFingerprintSha256,
			Error = diagnostic.Message ?? $"The connection failed ({diagnostic.ExceptionType}).",
			ErrorKind = failure.GetType().Name,
			Duration = duration,
		};
	}
}
