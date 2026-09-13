// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Adapts an open <see cref="DeviceSession"/> to <see cref="IDeviceOperations"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SendConfigAsync"/> passes <c>options</c> straight through to <see cref="DeviceSession.SendConfigAsync"/>, which
/// is the single place that decides the effective error pattern from <see cref="ConfigOptions.ErrorPattern"/>: a caller's own
/// pattern (an explicit empty string turns detection off), otherwise the sending driver's <see cref="DeviceDriver.DefaultErrorPattern"/>
/// (most built-in drivers have one). This adapter must not pre-resolve or fill in the pattern itself: doing so ahead of
/// Core would not know the difference between "the caller passed no pattern" (<see langword="null"/>, wants the driver default)
/// and "the caller passed an explicit empty string" (opts out), so it would silently undo an opt-out that
/// <see cref="NetTillerConfigActivities"/> made (<see cref="DeviceConfigOptions.NoDefaultErrorPattern"/>) by re-filling the
/// platform default before Core ever saw the empty string.
/// </para>
/// </remarks>
internal sealed class SessionDeviceOperations : IDeviceOperations
{
	private readonly DeviceSession _session;

	/// <summary>
	/// Initializes a new instance of the <see cref="SessionDeviceOperations"/> class.
	/// </summary>
	/// <param name="session">The open session. It is owned by the caller and must not be used concurrently.</param>
	public SessionDeviceOperations(DeviceSession session)
	{
		ArgumentNullException.ThrowIfNull(session);
		_session = session;
	}

	/// <inheritdoc/>
	public int ConfigLinesSent => _session.ConfigLinesSent;

	/// <inheritdoc/>
	public void NoteOperationFailure(Exception exception) => _session.NoteOperationFailure(exception);

	/// <inheritdoc/>
	public Task<CommandResult> SendCommandAsync(string command, CommandOptions? options, CancellationToken cancellationToken)
		=> _session.SendCommandAsync(command, options, cancellationToken);

	/// <inheritdoc/>
	/// <remarks>See the type remarks: <paramref name="options"/> reaches <see cref="DeviceSession.SendConfigAsync"/> unchanged.</remarks>
	public Task<ConfigResult> SendConfigAsync(IReadOnlyList<string> commands, ConfigOptions? options, CancellationToken cancellationToken)
		=> _session.SendConfigAsync(commands, options, cancellationToken);

}
