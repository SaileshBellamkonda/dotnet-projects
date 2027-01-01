// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The command policy of the sample: it refuses <c>reload</c>, the one command that the loopback device does not support, before anything is sent to the device.
/// </summary>
/// <remarks>
/// <para>
/// A policy answers one question, whether the commands of an operation may be sent, with a decision that carries a reason code and never the command, so a refusal cannot leak a secret that a command held. This one trims each
/// command, ignores case, and refuses a command whose first word is <c>reload</c>; <c>show reload-reason</c> is not refused. The client asks every policy before the operation starts, so a refused request is not seen by the
/// approval hook, the audit sink or the transcript sink. A policy is stateless and shared by every credential domain.
/// </para>
/// </remarks>
internal sealed partial class LoopbackCommandPolicy : ICommandPolicy
{
	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="commands"/> or one of its items is <see langword="null"/>.</exception>
	public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)
	{
		ArgumentNullException.ThrowIfNull(commands);

		for (int index = 0; index < commands.Count; index++)
		{
			string command = commands[index];
			ArgumentNullException.ThrowIfNull(command);

			if (DeniedCommand().IsMatch(command.AsSpan().Trim()))
			{
				return CommandPolicyDecision.Deny();
			}
		}

		return CommandPolicyDecision.Allow();
	}

	[GeneratedRegex(@"^reload\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DeniedCommand();
}
