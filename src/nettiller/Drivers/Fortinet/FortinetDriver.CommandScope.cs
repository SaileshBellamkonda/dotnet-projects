// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <content>The commands that a device with virtual domains takes only inside the global scope.</content>
internal sealed partial class FortinetDriver
{
	// Recorded on FortiOS 8.0.3: with virtual domains both are rejected at the top level and answered inside 'config global'.
	private static readonly string[] _globalCommands = ["get system interface physical", "diagnose hardware deviceinfo nic"];

	/// <inheritdoc/>
	/// <remarks>
	/// With virtual domains, a command about the hardware of a port is typed inside <c>config global</c>. A session that is in a block already, which is the scope of its caller, gets no line of the driver.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceModeException">The device rejected <c>config global</c>: the account has no access to the global scope.</exception>
	/// <exception cref="DeviceReadTimeoutException">A line was not answered; the scope the shell is in is not known.</exception>
	protected override async ValueTask<bool> EnterCommandScopeAsync(DriverContext context, string command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(command);

		if (!_virtualDomains || !IsGlobalCommand(command.AsSpan().Trim()))
		{
			return false;
		}

		// Asked for and not remembered: a raw write can have moved the shell since the last prompt was read.
		_ = await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false);
		if (FortinetBlocks.ShowsBlock(context.CurrentPrompt))
		{
			return false;
		}

		// Marked before the write: a command that is cut off may have changed the scope all the same.
		_sendUnfinished = true;
		await SendUnwrappedScopeLineAsync(context, ENTER_GLOBAL_COMMAND, cancellationToken).ConfigureAwait(false);
		return true;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	protected override async ValueTask LeaveCommandScopeAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		await SendUnwrappedScopeLineAsync(context, END_COMMAND, cancellationToken).ConfigureAwait(false);
		_sendUnfinished = false;
	}

	private static bool IsGlobalCommand(ReadOnlySpan<char> command)
	{
		foreach (string global in _globalCommands)
		{
			if (command.StartsWith(global, StringComparison.Ordinal) && (command.Length == global.Length || command[global.Length] == ' '))
			{
				return true;
			}
		}

		return false;
	}
}
