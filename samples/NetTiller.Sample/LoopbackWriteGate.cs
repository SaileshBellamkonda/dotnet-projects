// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The session write gate of the sample: it refuses the text of a dangerous command (<c>reload</c>, <c>erase</c>, <c>write erase</c>, <c>format</c> and <c>delete</c>) at the one place that sees every write of a caller, the session,
/// before anything of the write reaches the device.
/// </summary>
/// <remarks>
/// <para>
/// A gate sees what the command policy of the sample (<see cref="SampleScopeBuilderExtensions.AddSampleCommandPolicy"/>) cannot. The policy judges the commands that a client call is given, before the call starts; the gate judges the
/// text that a session writes for its caller, wherever the session came from, so it also covers the commands that a caller sends on a session it holds (<c>ExecuteAsync</c> and <c>OpenAsync</c>) and the batch and
/// configuration steps of the product. That is why <c>reload</c> is on the list although the policy refuses it too: a client call is refused by the policy before it starts, and a session that a caller holds is refused by the gate.
/// </para>
/// <para>
/// The gate reads each line of each pending write, trims it, ignores case, and refuses the write when the first word of a line is on the list (<c>write erase</c> counts as one command); <c>show erase-log</c> and <c>formatted</c> are
/// not refused. It answers with the reason code <see cref="DENIED_CODE"/> and never with the text, so a refusal cannot leak a secret that a command held; the session turns the answer into a
/// <see cref="DeviceUnsupportedException"/> with fixed text, leaves itself usable, and the audit sink gets one event with <see cref="AuditOutcome.Denied"/>. Only the text of the caller is asked about: the login, the Enter that finds
/// the prompt and the logout are the engine's own and stay ungated.
/// </para>
/// <para>
/// A gate judges text and is not authorization. A device accepts abbreviations and aliases (<c>wr er</c> on a device that knows <c>write erase</c>) that a list of written forms does not hold, and a raw write can split a
/// command below any text rule; a host that needs more than a safety net puts the rule where the authority is. The gate keeps no state, so one instance serves every credential domain and every caller, and it answers at once
/// without waiting, which is what a gate must do: it holds the session, and so the device slot, while it decides.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed partial class LoopbackWriteGate : ISessionWriteGate
{
	/// <summary>The reason code of a refusal: <c>sample.dangerous-command</c>. It is all that a refusal tells the caller.</summary>
	public const string DENIED_CODE = "sample.dangerous-command";

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		foreach (GatedWrite write in request.Writes)
		{
			// A raw write can hold several lines, and a line can be preceded by white space the session does not remove, so every line is judged on its own, trimmed at both ends.
			foreach (ReadOnlySpan<char> line in write.Text.AsSpan().EnumerateLines())
			{
				if (DangerousCommand().IsMatch(line.Trim()))
				{
					return ValueTask.FromResult(CommandPolicyDecision.Deny(DENIED_CODE));
				}
			}
		}

		return ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	[GeneratedRegex(@"^(?:reload|erase|format|delete|write\s+erase)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DangerousCommand();
}
