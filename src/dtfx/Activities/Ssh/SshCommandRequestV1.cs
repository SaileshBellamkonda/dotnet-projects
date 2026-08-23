// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents a request to execute a single command over SSH within a DTFx orchestration.
/// </summary>
/// <param name="Command">The command line to execute on the remote host.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The command runs in its own SSH exec channel with no interactive shell attached. To rely on shell features such
/// as pipelines, environment variables, or working-directory changes, invoke a shell explicitly, for example
/// <c>bash -lc 'set -euo pipefail; cd /opt/app &amp;&amp; ./deploy.sh'</c>.
/// </para>
/// <para>
/// <see cref="Command"/> is persisted verbatim in the DTFx orchestration history. Never interpolate a secret into
/// the command text; read secrets from the remote environment instead.
/// </para>
/// </remarks>
/// <seealso cref="SshCommandResultV1"/>
/// <seealso cref="SshRequestOptions"/>
public record SshCommandRequestV1(string Command, SshConnectionOverrideV1? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets flags controlling output capture and non-zero-exit behavior.
	/// </summary>
	/// <value>An <see cref="SshRequestOptions"/> value. Defaults to <see cref="SshRequestOptions.None"/>.</value>
	public SshRequestOptions Options { get; init; } = SshRequestOptions.None;

	/// <summary>
	/// Gets or sets the maximum time to wait for the command to complete.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/>, or <see langword="null"/> to use the configured default command timeout.</value>
	public TimeSpan? CommandTimeout { get; init; }
}
