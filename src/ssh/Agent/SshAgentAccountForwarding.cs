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
	private const string PIPES = @"\\.\pipe\";
	private const string PREFIX = "sshagent";

	public string RequestName => requestName;

	public string ProtocolName => SshAgentListenerFactory.PROTOCOL_NAME;

	public bool TryRead(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out SshAccountForwardingRequest? request)
	{
		request = new SshAccountForwardingRequest
		{
			Binding = new SshForwardingEndpoint(string.Empty, 0),
			ChannelType = channelType,
			MaximumChannels = options.MaximumChannels,
			IsAnswer = binding => binding.Port == 0
				&& (OperatingSystem.IsWindows() ? IsPipeName(binding.Address) : IsSocketPath(binding.Address, options.Directory)),
			Variables = static binding => new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[SshAgentEnvironmentSource.VARIABLE] = binding.Address,
			},
			OpenData = static _ => [],
		};

		return true;
	}

	// The pipe of SshNamedPipeAgentListener, of this computer and with a random name.
	private static bool IsPipeName(string path) =>
		path.StartsWith(PIPES, StringComparison.Ordinal) && IsRandomName(path[PIPES.Length..], digits: 32);

	private static bool IsRandomName(string? name, int digits) =>
		name is not null
			&& name.Length == PREFIX.Length + digits
			&& name.StartsWith(PREFIX, StringComparison.Ordinal)
			&& name.Skip(PREFIX.Length).All(char.IsAsciiHexDigitLower);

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
			&& IsRandomName(Path.GetFileName(folder), digits: 24)
			&& (parent is null || Path.GetDirectoryName(folder) == Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)));
	}
}
