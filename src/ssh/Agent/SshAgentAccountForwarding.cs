// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Agent;

/// <summary>Agent forwarding of a session on a server with operating system accounts.</summary>
/// <remarks>Specification: RFC 9987 section 7.</remarks>
internal sealed class SshAgentAccountForwarding(string requestName, string channelType, SshAgentForwardingOptions options)
	: ISshAccountForwarding
{
	public string RequestName => requestName;

	public string ProtocolName => SshAgentListenerFactory.PROTOCOL_NAME;

	public bool TryRead(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out SshAccountForwardingRequest? request)
	{
		request = new SshAccountForwardingRequest
		{
			Binding = new SshForwardingEndpoint(string.Empty, 0),
			ChannelType = channelType,
			MaximumChannels = options.MaximumChannels,
			IsAnswer = binding => binding.Port == 0 && IsSocketPath(binding.Address, options.Directory),
			Variables = static binding => new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[SshAgentEnvironmentSource.VARIABLE] = binding.Address,
			},
			OpenData = static _ => [],
		};

		return true;
	}

	// The path of SshUnixAgentListener: a folder with a random name, below the configured one when there is one, and the
	// socket in it. It reaches the variables of the programs and the audit trail.
	private static bool IsSocketPath(string path, string? parent)
	{
		string? folder = Path.GetDirectoryName(path);

		return path.Length <= 1024
			&& !path.Any(char.IsControl)
			&& folder is not null
			&& Path.IsPathFullyQualified(path)
			&& Path.GetFullPath(path) == path
			&& Path.GetFileName(path) == "agent.sock"
			&& Path.GetFileName(folder) is { Length: 32 } name
			&& name.StartsWith("sshagent", StringComparison.Ordinal)
			&& name.Skip(8).All(char.IsAsciiHexDigitLower)
			&& (parent is null || Path.GetDirectoryName(folder) == Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)));
	}
}
