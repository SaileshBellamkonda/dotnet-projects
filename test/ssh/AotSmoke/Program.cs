// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Ssh.AotSmoke;
using GoldBull.Ssh.Server.Separation;

// The smoke host of the SSH libraries. Exit code 0: every check held. 1: a check failed or a step threw. 3: "expect-native" was given and the program is not running as native code.
// The lines on standard output are the same in every build mode and on every platform; they are compared with expected-output.txt.
// Started by its own server as one of its child processes, the program does that work and nothing else.
if ((OperatingSystem.IsLinux() || OperatingSystem.IsWindows()) && await SshServerProcess.TryRunChildAsync(args, AccountLogin.ChildServices))
{
	return Environment.ExitCode;
}

// A login of an account, which the tests that need root or SYSTEM run.
if ((OperatingSystem.IsLinux() || OperatingSystem.IsWindows()) && args is [AccountLogin.VERB, var account, var password])
{
	using CancellationTokenSource bound = new(TimeSpan.FromMinutes(1));

	return await AccountLogin.RunAsync(account, password, bound.Token);
}

bool expectNative = args.Contains("expect-native", StringComparer.Ordinal);

if (expectNative && RuntimeFeature.IsDynamicCodeSupported)
{
	await Console.Error.WriteLineAsync("expect-native was given, but the program runs with dynamic code support: it is not a native-AOT build.");
	return 3;
}

using CancellationTokenSource limit = new(TimeSpan.FromMinutes(3));
using Telemetry telemetry = new();

try
{
	await using SmokeServer server = await SmokeServer.StartAsync(limit.Token);
	await using SmokeClient client = new(server);

	await SessionSteps.RunAsync(client, limit.Token);
	await SftpSteps.RunAsync(client, limit.Token);
	await TunnelSteps.RunAsync(client, limit.Token);
	await AlgorithmSteps.RunAsync(server, limit.Token);
	await MiddlewareSteps.RunAsync(server, limit.Token);
	await server.StopAsync();
	server.Audit.Report();
	telemetry.Report();
}
#pragma warning disable CA1031 // The verdict of the program: whatever stops a step fails the run.
catch (Exception exception)
#pragma warning restore CA1031
{
	await Console.Error.WriteLineAsync(exception.ToString());
	SmokeOutput.Check("every step ran to its end", condition: false);
}

SmokeOutput.Result();

return SmokeOutput.Failures == 0 ? 0 : 1;
