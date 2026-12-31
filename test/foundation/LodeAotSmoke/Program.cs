// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// The smoke host of the Lode library. Exit code 0: it ran to the end. 3: "expect-native" was given and the program is not running as native code.
// The lines on standard output are the same in every build mode; they are compared with expected-output.txt.
bool expectNative = args.Contains("expect-native", StringComparer.Ordinal);
if (expectNative && RuntimeFeature.IsDynamicCodeSupported)
{
	await Console.Error.WriteLineAsync("expect-native was given, but the program runs with dynamic code support: it is not a native-AOT build.").ConfigureAwait(false);
	return 3;
}

foreach (LodeDiagnosticSeverity severity in Enum.GetValues<LodeDiagnosticSeverity>())
{
	Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"severity {(int)severity}: {severity}"));
}

// Generated serializer metadata: binding, a polymorphic slot, and writing, all without reflection.
DrawingContext context = new();
LodeDeserializeResult<Drawing> read = LodeSerializer.Deserialize<Drawing>("name: \"wheel\"; shape: @Disc({ r: 2.5 })"u8, context);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"read: {read.Value}"));
Console.Write(Encoding.UTF8.GetString(LodeSerializer.Serialize(read.Value!, context)).ReplaceLineEndings("\n"));

return 0;
