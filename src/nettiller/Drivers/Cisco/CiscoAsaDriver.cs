// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Cisco ASA firewall driver: a Cisco-style command line whose session is brought to privileged mode while it is prepared, with several security contexts and a console that is widened from configuration mode.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Cisco ASA platform description and the shared pieces of the Cisco family): the prompts, the context commands, the paging command, <c>enable</c> with its secret,
/// <c>configure terminal</c> as one configuration mode, <c>write mem</c>, the <c>ERROR:</c> rejection, and the line ends of the firewall. The class adds what data cannot say: the order in which a session is prepared,
/// the dialogue of <c>login</c> for a session without an enable secret, and an <c>enable</c> that is judged by the prompt that follows the secret.
/// </para>
/// <para>
/// Serves <c>cisco_asa</c>, over SSH only. There is no commit model: lines take effect as they are typed.
/// </para>
/// </remarks>
internal sealed partial class CiscoAsaDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="CiscoAsaDriver"/> class.</summary>
	public CiscoAsaDriver()
		: base(CiscoAsaPlatform.Descriptor)
	{
	}

	/// <inheritdoc/>
	protected override string EnableFailureMessage => ENABLE_FAILURE_MESSAGE;

	/// <inheritdoc/>
	/// <remarks>Waits for a first prompt, proves with an empty line that the command line answers, reaches the privileged mode, widens the console and turns paging off. The prompt, never the text of a reply, decides the mode.</remarks>
	protected override async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		// A banner can end like a prompt, so this one proves nothing; the prompt that answers an empty line does.
		DriverRead greeting = DriverRead.ToPrompt(context.Descriptor.Timing.PreparationTimeout) with { Settle = TimeSpan.Zero };
		RequireComplete(context, await context.ReadUntilAsync(greeting, cancellationToken).ConfigureAwait(false));

		_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		await ReachPrivilegedModeAsync(context, cancellationToken).ConfigureAwait(false);

		// The firewall rejects both commands at the unprivileged prompt.
		await WidenConsoleAsync(context, cancellationToken).ConfigureAwait(false);
		await RunSetupAsync(context, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceModeException">The firewall asked for the secret again after it was typed, or the prompt after the secret is not the privileged one.</exception>
	/// <remarks>
	/// <para>
	/// Looks at the prompt first and writes nothing when it is the privileged one. Otherwise it writes <c>enable</c> and reads up to the question for the secret or the privileged prompt. The secret is typed once,
	/// in answer to the question, and the read that follows ends at the next prompt; the privileged mode is judged by that prompt alone, with no further check, so the Enter that would ask the firewall again is not written.
	/// </para>
	/// <para>The failure carries a fixed message that names neither the secret nor any text of the firewall.</para>
	/// </remarks>
	protected override async ValueTask<string> EnterEnableAsync(DriverContext context, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		// The firewall's prompt after the secret is the answer: nothing is rebased and the prompt is not probed again, so the shared flow is told not to.
		return await EnterEnableAsync(context, command, EnableFailureMessage, probeAfter: false, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask ReachPrivilegedModeAsync(DriverContext context, CancellationToken cancellationToken)
	{
		if (context.HasPrivilegedModeSecret)
		{
			_ = await EnterEnableAsync(context, command: null, cancellationToken).ConfigureAwait(false);
			return;
		}

		// The dialogue runs even at a privileged prompt: it is what authenticates the user.
		await RunLoginDialogueAsync(context, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask WidenConsoleAsync(DriverContext context, CancellationToken cancellationToken)
	{
		try
		{
			_ = await EnterConfigAsync(context, command: null, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceModeException ex)
		{
			// Only a refusal is passed over: a firewall that does not answer fails the open with its timeout.
			IgnoredFailure(context.Logger, ex, context.Descriptor.Name);
			return;
		}

		await RunStepsAsync(context, [CiscoAsaPlatform.TerminalWidth], cancellationToken).ConfigureAwait(false);
		_ = await ExitConfigAsync(context, cancellationToken).ConfigureAwait(false);
	}
}
