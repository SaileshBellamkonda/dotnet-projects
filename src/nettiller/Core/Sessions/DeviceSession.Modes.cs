// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	/// <summary>Enters configuration mode.</summary>
	/// <param name="configCommand">The command that enters the mode, or <see langword="null"/> or empty for the one of the platform.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output; empty when the session was already in the mode or the platform has none.</returns>
	/// <exception cref="ArgumentException"><paramref name="configCommand"/> is not one line of printable text; nothing was sent.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused <paramref name="configCommand"/>; nothing was sent.</exception>
	/// <exception cref="DeviceModeException">The device did not enter the mode.</exception>
	/// <exception cref="ObjectDisposedException">The session is disposed.</exception>
	/// <remarks>
	/// <para>
	/// The session asks the device where it is first, and writes no command when it is in the mode already. The write gate (<see cref="DeviceConnectionOptions.WriteGate"/>) is asked about a command of the caller, not about
	/// the one of the platform. This method supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public Task<string> EnterConfigModeAsync(string? configCommand = null, CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		string? command = string.IsNullOrEmpty(configCommand) ? null : configCommand;
		return RunAsync(
			_driver.Platform.Timing.ModeCheckSettle,
			async token =>
			{
				if (command is not null)
				{
					ValidateBeforeSending(() => CommandText.ThrowIfNotSingleLine(command, nameof(configCommand)));
					await AdmitAsync(WriteKind.ConfigModeCommand, command.TrimEnd(), token).ConfigureAwait(false);
				}

				return _context.TakeReply(await _driver.EnterConfigAsync(_context, command, token).ConfigureAwait(false));
			},
			cancellationToken);
	}

	/// <summary>Leaves configuration mode.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output; empty when the session was not in the mode or the platform has none.</returns>
	/// <exception cref="DeviceModeException">The session is still in the mode.</exception>
	/// <exception cref="ObjectDisposedException">The session is disposed.</exception>
	/// <remarks>
	/// <para>
	/// Uncommitted lines are discarded first where the platform does not keep them. A session on an enable-mode platform that logged in as a privileged user stays in that mode. This method supports cancellation via the
	/// <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public Task<string> ExitConfigModeAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.ModeCheckSettle,
			async token =>
			{
				string output = await _driver.ExitConfigAsync(_context, token).ConfigureAwait(false);
				NoteConfigModeLeft();
				return _context.TakeReply(output);
			},
			cancellationToken);
	}

	/// <summary>Enters the privileged (enable) mode.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output; empty when the session was already privileged or the platform has no such mode.</returns>
	/// <exception cref="DeviceModeException">The device did not become privileged.</exception>
	internal Task<string> EnableAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		return RunAsync(_driver.Platform.Timing.ModeCheckSettle, token => _driver.EnterEnableAsync(_context, null, token), cancellationToken);
	}

	/// <summary>Leaves the privileged (enable) mode.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output; empty when the session was not privileged.</returns>
	/// <exception cref="DeviceModeException">The session is still privileged after the exit command.</exception>
	internal Task<string> ExitEnableModeAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		return RunAsync(_driver.Platform.Timing.ModeCheckSettle, token => _driver.ExitEnableAsync(_context, token), cancellationToken);
	}

	/// <summary>Finds the prompt the session is at, by sending Enter and reading the reply.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the prompt, cut and trimmed.</returns>
	/// <exception cref="DevicePromptNotFoundException">No prompt came within the read timeout.</exception>
	/// <exception cref="ObjectDisposedException">The session is disposed.</exception>
	/// <remarks>The connection probe uses it to report the prompt the device shows now.</remarks>
	internal Task<string> FindPromptAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token => (await _context.FindPromptAsync(clear: true, rebase: false, token).ConfigureAwait(false)).Trim(),
			cancellationToken);
	}

	/// <summary>Checks whether the session is privileged, by reading the prompt.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns <see langword="true"/> when the prompt shows a privileged mode, or when the platform has no such mode.</returns>
	/// <exception cref="ObjectDisposedException">The session is disposed.</exception>
	/// <remarks>
	/// <para>
	/// The check sends the Enter key and reads the prompt that answers, so it writes to the device. The write is the engine's own: the write
	/// gate (<see cref="DeviceConnectionOptions.WriteGate"/>) is not asked about it. A platform that has no privileged mode answers <see langword="true"/> without writing. This method supports cancellation via the
	/// <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.ModeCheckSettle,
			async token => !_driver.SupportsEnableMode || DescriptorFlows.IsPrivileged(await _context.ProbePromptAsync(token).ConfigureAwait(false)),
			cancellationToken);
	}

	/// <summary>Checks whether the session is in configuration mode, by reading the prompt.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns <see langword="true"/> when the prompt shows the configuration mode, or when the platform has none.</returns>
	internal Task<bool> IsInConfigModeAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.ModeCheckSettle,
			async token =>
			{
				if (!_driver.SupportsConfigMode)
				{
					return true;
				}

				PlatformMode mode = await _context.ProbePromptAsync(token).ConfigureAwait(false);
				return _driver.Platform.Config is { IsEnableMode: true } ? DescriptorFlows.IsPrivileged(mode) : mode == _driver.Platform.Config!.TargetMode;
			},
			cancellationToken);
	}
}
