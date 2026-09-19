// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The command policy that denies the commands that the list of dangerous commands of the platform of a request holds.
/// </summary>
/// <remarks>
/// <para>
/// The policy reads the description of the platform that the device type of the request names from the driver registry of the container, so an alias of a platform answers with the list of the platform, and a device type that no driver is registered for, or
/// whose platform has no list, is allowed: it judges the commands of the platforms that have a list and nothing else. The list is read at each request, so a list that was attached before the registry was built is the one in force and the policy keeps no copy of it.
/// </para>
/// <para>
/// A denial carries the reason code <see cref="DENIED_CODE"/> and nothing else: never the command or the command of the list that matched. The policy decides from the request alone and keeps no state, so it is safe for concurrent calls. It covers what a
/// command policy covers (see <see cref="ICommandPolicy"/>), which is the commands that a caller sends with the client; the commands of a caller-defined operation or of a session that was opened by hand do not pass it, and are judged by
/// <see cref="DangerousCommandWriteGate"/>, which reads the same list and answers with the same reason code.
/// </para>
/// </remarks>
/// <param name="registry">The driver registry of the container.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by the factory that registers it as the implementation of ICommandPolicy, so it is not actually unused.")]
internal sealed class DangerousCommandPolicy(DeviceDriverRegistry registry) : ICommandPolicy
{
	/// <summary>The reason code of a request that holds a command that the list of its platform denies.</summary>
	internal const string DENIED_CODE = "deny-list.dangerous-command";

	private static readonly CommandPolicyDecision _allowed = CommandPolicyDecision.Allow();

	private static readonly CommandPolicyDecision _denied = CommandPolicyDecision.Deny(DENIED_CODE);

	/// <inheritdoc/>
	public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(commands);

		if (!DangerousCommandList.TryGetFor(registry, context.DeviceType, out DangerousCommandList? list))
		{
			return _allowed;
		}

		for (int index = 0; index < commands.Count; index++)
		{
			string command = commands[index];
			ArgumentNullException.ThrowIfNull(command);

			if (list.Denies(command))
			{
				return _denied;
			}
		}

		return _allowed;
	}
}
