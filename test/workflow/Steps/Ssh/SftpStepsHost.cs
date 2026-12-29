// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>Builds the SFTP steps over a stand-in for the server, with options that resolve to a connection.</summary>
internal static class SftpStepsHost
{
	internal const string PASSWORD = "zq7-sftp-password";
	internal const string PASSPHRASE = "zq8-sftp-passphrase";

	public static SshOptions Options() => new()
	{
		Host = "sftp.example.test",
		Username = "user",
		Password = PASSWORD,
		HostKeyVerification = SshHostKeyVerificationMode.AcceptAny,
	};

	public static SftpSteps Over(SshOptions options, ISftpConnection server, ILogger<SftpSteps>? logger = null)
		=> new(options, logger, meterFactory: null, (_, _) => Task.FromResult(server));

	/// <summary>Steps for a request that has to fail before any connection is opened.</summary>
	public static SftpSteps NeverConnects(SshOptions options)
		=> new(options, logger: null, meterFactory: null, static (_, _) => throw new InvalidOperationException("The step connected."));
}
