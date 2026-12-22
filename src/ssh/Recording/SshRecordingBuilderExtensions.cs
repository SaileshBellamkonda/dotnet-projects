// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Adds session recording to a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshRecordingBuilderExtensions
{
	/// <summary>Adds the built-in recorder. It records nothing until the settings turn it on.</summary>
	/// <remarks>
	/// The recorder is a singleton <see cref="SshSessionRecorder"/> of the container, registered as the session recorder
	/// with the audit pipeline of the server. The storage is checked when the host starts, and the start fails with an
	/// options validation error that names the directory when it cannot be written.
	/// </remarks>
	/// <param name="scope">The observability scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns>The same scope.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope is <see langword="null"/> or the owner is blank.</exception>
	public static ISshObservabilityBuilder AddSessionRecording(this ISshObservabilityBuilder scope, string owner, Action<SshRecordingOptions>? configure = null) =>
		throw new NotImplementedException();
}
