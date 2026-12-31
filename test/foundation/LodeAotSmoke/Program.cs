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
LodeDeserializeResult<Drawing> read = LodeSerializer.Deserialize<Drawing>("name: \"wheel\"; shape: @Disc({ r: 2.5 }); finish: \"Matte\"; mark: \"x\"; drawn: 2026-12-12T09:30:00+02:00; layers: [2, 1]"u8, context);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"read: {read.Value!.Shape} {read.Value.Finish} {read.Value.Mark} {read.Value.Drawn:O} {read.Value.Layers.Count}"));
Console.Write(Encoding.UTF8.GetString(LodeSerializer.Serialize(read.Value!, context)).ReplaceLineEndings("\n"));
LodeDeserializeResult<Catalog> catalog = LodeSerializer.Deserialize<Catalog>("layout: [\"Left\", \"Top\"]; names: [\"b\", \"a\"]; frozen: [1]; array: [1, 2]; stack: [2, 1]; queue: [1, 2]; sorted: {\"2\": \"b\"; \"1\": \"a\"}; finishes: {Matte: 1}; data: b\"AQID\"; pair: [1, \"a\"]; long: [1, 2, 3, 4, 5, 6, 7, 8]; entry: {key: \"id\"; value: \"x\"}; version: \"1.2\"; endPoint: \"[::1]:80\"; network: \"10.0.0.0/8\"; pattern: {pattern: \"a+\"; options: [\"IgnoreCase\"]}"u8, context);
Console.WriteLine($"catalog: {Encoding.UTF8.GetString(LodeSerializer.Serialize(catalog.Value!, context)).ReplaceLineEndings(" ")}");

return 0;
