// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Huawei VRP driver for routers, switches and firewalls whose configuration lines take effect as they are typed.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Huawei VRP platform description): the prompt in its user-view, system-view and hot-standby forms, <c>screen-length 0 temporary</c>, <c>system-view</c> and <c>return</c>,
/// <c>save</c> with its confirmation, the rejection of a line, and the commands that read the configuration. The class adds what data cannot say: after an SSH login nothing is written before the device shows its
/// first prompt, so a question on the screen fails the open instead of taking the Enter key of the open as its answer.
/// </para>
/// <para>
/// Serves <c>huawei</c> and <c>huawei_vrp</c>, over SSH and Telnet. There is no enable mode and no commit model; a request to commit is refused.
/// </para>
/// <para>
/// Over Telnet the transport carries no authentication, so the session logs in with the dialogue the platform describes: the user name and the password are each written with the Enter key, and the login ends at the first
/// prompt. A user-name question that comes back after the password was written fails the login at once, and the password is never written twice.
/// </para>
/// <para>
/// No other question a device may ask during or after a login is answered.
/// </para>
/// </remarks>
internal sealed class HuaweiDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="HuaweiDriver"/> class.</summary>
	public HuaweiDriver()
		: base(HuaweiPlatform.Descriptor)
	{
	}

	/// <summary>Waits for the first prompt of an SSH login and writes nothing.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the first prompt was read.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceReadTimeoutException">The prompt did not come within the read timeout of the session.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit of the session.</exception>
	protected override ValueTask LoginAsync(DriverContext context, CancellationToken cancellationToken) => AwaitFirstPromptAsync(context, cancellationToken);

	/// <summary>Reads to the first prompt and writes nothing.</summary>
	/// <param name="context">What the read can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the prompt was read.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceReadTimeoutException">The prompt did not come within the read timeout of the session.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit of the session.</exception>
	internal static async ValueTask AwaitFirstPromptAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		RequireComplete(context, await context.ReadUntilPromptAsync(cancellationToken).ConfigureAwait(false));
	}
}
