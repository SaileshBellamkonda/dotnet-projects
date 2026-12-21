// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Json.AotSmoke;

// The smoke host of the JSON engines. Exit code 0: every check held. 1: a check failed or a step threw. 3: "expect-native" was given and the program is not running as native code.
// The lines on standard output are the same in every build mode; CI compares them with expected-output.txt.
bool expectNative = args.Contains("expect-native", StringComparer.Ordinal);
if (expectNative && RuntimeFeature.IsDynamicCodeSupported)
{
	await Console.Error.WriteLineAsync("expect-native was given, but the program runs with dynamic code support: it is not a native-AOT build.");
	return 3;
}

JsonLogicSteps.Run();
JmesPathSteps.Run();
PointerSteps.Run();
PatchSteps.Run();
TypedResultSteps.Run();
ExtensionSteps.Run();
SmokeOutput.Result();
return SmokeOutput.Failures == 0 ? 0 : 1;
