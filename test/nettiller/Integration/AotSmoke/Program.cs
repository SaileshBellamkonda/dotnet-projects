// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Integration.AotSmoke;
using GoldBull.NetTiller.Integration.AotSmoke.Steps;

// The smoke host of the NetTiller libraries. Exit code 0: every step ran and every check held. 1: a check failed or a step threw. 2: the run did not finish in time. 3: "expect-native" was
// given and the program is not running as native code. The lines on standard output are the same in every build mode; CI compares them with expected-output.txt.
bool expectNative = args.Contains("expect-native", StringComparer.Ordinal);
if (expectNative && RuntimeFeature.IsDynamicCodeSupported)
{
	await Console.Error.WriteLineAsync("expect-native was given, but the program runs with dynamic code support: it is not a native-AOT build.");
	return 3;
}

string root = Path.Combine(Path.GetTempPath(), "nettiller-aot-smoke-" + Guid.NewGuid().ToString("N"));
_ = Directory.CreateDirectory(root);

using CancellationTokenSource deadline = new(TimeSpan.FromMinutes(4));
SmokeStep[] steps =
[
	new("drivers", DriverRegistryStep.RunAsync),
	new("options", OptionsStep.RunAsync),
	new("commands", CommandsStep.RunAsync),
	new("config", ConfigStep.RunAsync),
	new("detect", DetectStep.RunAsync),
	new("text", TextStep.RunAsync),
	new("parsers", ParserStep.RunAsync),
	new("structured", StructuredStep.RunAsync),
	new("embedded", EmbeddedStep.RunAsync),
	new("health", HealthStep.RunAsync),
	new("telemetry", TelemetryStep.RunAsync),
	new("features", FeaturesStep.RunAsync),
	new("seams", SeamsStep.RunAsync),
	new("lease", LeaseStep.RunAsync),
	new("files", FilesStep.RunAsync),
	new("restconf", RestConfStep.RunAsync),
	new("netconf", NetConfStep.RunAsync),
	new("transcripts", TranscriptStep.RunAsync),
	new("ssh", SshStep.RunAsync),
];

SmokeHost host = SmokeHost.Create(root);
bool finished;
try
{
	finished = await SmokeRunner.RunAsync(steps, host, deadline.Token);
}
finally
{
	await host.DisposeAsync();
	try
	{
		Directory.Delete(root, recursive: true);
	}
	catch (IOException)
	{
		// The directory is a scratch directory of the operating system.
	}
}

SmokeOutput.Section("result");
SmokeOutput.Fact("failed checks", SmokeOutput.Number(SmokeOutput.Failures));
return !finished ? 2 : SmokeOutput.Failures == 0 ? 0 : 1;
