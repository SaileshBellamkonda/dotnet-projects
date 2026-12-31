// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.AotSmoke;

// The smoke host of the Lode library. Exit code 0: it printed the lines of expected-output.txt. 1: it printed others.
// 3: "expect-native" was given and the program is not running as native code.
// The lines on standard output are the same in every build mode.
bool expectNative = args.Contains("expect-native", StringComparer.Ordinal);
if (expectNative && RuntimeFeature.IsDynamicCodeSupported)
{
	await Console.Error.WriteLineAsync("expect-native was given, but the program runs with dynamic code support: it is not a native-AOT build.").ConfigureAwait(false);
	return 3;
}

StringBuilder output = new();
foreach (LodeDiagnosticSeverity severity in Enum.GetValues<LodeDiagnosticSeverity>())
{
	output.AppendLine(string.Create(CultureInfo.InvariantCulture, $"severity {(int)severity}: {severity}"));
}

// Generated serializer metadata: binding, a polymorphic slot, and writing, all without reflection.
DrawingContext context = new();
LodeDeserializeResult<Drawing> read = LodeSerializer.Deserialize<Drawing>("name: \"wheel\"; shape: @Disc({ r: 2.5 }); finish: \"Matte\"; mark: \"x\"; drawn: 2026-12-12T09:30:00+02:00; layers: [2, 1]"u8, context);
Drawing drawing = read.Value ?? throw new InvalidOperationException("The drawing was not read.");
output.AppendLine(string.Create(CultureInfo.InvariantCulture, $"read: {drawing.Shape} {drawing.Finish} {drawing.Mark} {drawing.Drawn:O} {drawing.Layers.Count}"));
output.Append(Encoding.UTF8.GetString(LodeSerializer.Serialize(drawing, context)).ReplaceLineEndings("\n"));
LodeDeserializeResult<Catalog> catalog = LodeSerializer.Deserialize<Catalog>("layout: [\"Left\", \"Top\"]; names: [\"b\", \"a\"]; frozen: [1]; array: [1, 2]; stack: [2, 1]; queue: [1, 2]; sorted: {\"2\": \"b\"; \"1\": \"a\"}; finishes: {Matte: 1}; data: b\"AQID\"; pair: [1, \"a\"]; long: [1, 2, 3, 4, 5, 6, 7, 8]; entry: {key: \"id\"; value: \"x\"}; version: \"1.2\"; endPoint: \"[::1]:80\"; network: \"10.0.0.0/8\"; pattern: {pattern: \"a+\"; options: [\"IgnoreCase\"]}"u8, context);
Catalog listed = catalog.Value ?? throw new InvalidOperationException("The catalog was not read.");
output.AppendLine($"catalog: {Encoding.UTF8.GetString(LodeSerializer.Serialize(listed, context)).ReplaceLineEndings(" ")}");

// Generated metadata refuses a tag that no record registered.
LodeDeserializeResult<Drawing> refused = LodeSerializer.Deserialize<Drawing>("name: \"x\"; shape: @Hexagon({}); finish: \"Matte\"; mark: \"x\"; drawn: 2026-12-12T09:30:00Z; layers: []"u8, context);
foreach (LodeDiagnostic diagnostic in refused.Diagnostics)
{
	output.AppendLine(string.Create(CultureInfo.InvariantCulture, $"refused: {diagnostic.Code} {diagnostic.Line}:{diagnostic.Column} {refused.Value is null}"));
}

// The core: reading to the data model, writing it, converting to JSON and back, and a diagnostic.
Utf8LodeReader reader = new("name: \"gate\"; ports: [80, 443]; wait: 1min30s; data: b\"AQID\"; at: 2026-12-12T09:30:00+02:00; ratio: 19.90; id: @uuid(\"3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11\"); kind: @Disc({ r: 1 })"u8);
LodeNode document = reader.ReadDocument().Document ?? throw new InvalidOperationException("The sample was not read.");
ArrayBufferWriter<byte> written = new();
output.AppendLine($"written: {new LodeWriter(written).TryWrite(document, out _)}");
output.AppendLine(Encoding.UTF8.GetString(written.WrittenSpan).ReplaceLineEndings("\n"));
ArrayBufferWriter<byte> json = new();
output.AppendLine($"json diagnostics: {LodeToJson.Convert("name: \"gate\"; ports: [80, 443]; ratio: 19.90; wait: 1min30s; data: b\"AQID\""u8, json).Count}");
output.AppendLine(Encoding.UTF8.GetString(json.WrittenSpan));
ArrayBufferWriter<byte> back = new();
LodeNode converted = JsonToLode.Read(json.WrittenSpan).Document ?? throw new InvalidOperationException("The JSON was not read.");
output.AppendLine($"from json: {new LodeWriter(back).TryWrite(converted, out _)}");
output.AppendLine(Encoding.UTF8.GetString(back.WrittenSpan).ReplaceLineEndings("\n"));
foreach (LodeDiagnostic diagnostic in new Utf8LodeReader("a: 1; a: 2"u8).ReadDocument().Diagnostics)
{
	output.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Code} {diagnostic.Line}:{diagnostic.Column} {diagnostic.Message}"));
}

// The full profile: names, operators, a comprehension, an import, a host function and a failing evaluation.
LodeHostFunctions functions = new();
functions.Register("host.twice", static (arguments, _) => ValueTask.FromResult<LodeNode>(new LodeInteger(((LodeInteger)arguments[0]).Value * 2)));
LodeEvaluationOptions evaluation = new() { HostFunctions = functions, ImportResolver = new Imports() };
LodeReadResult evaluated = await LodeEvaluator.EvaluateAsync(
	"import \"base.lode\" as base\nlet ports: [80, 443]\nopen: ([for p in ports if p > 100 : host.twice(p) + base.offset])\nname: t\"svc-${len(ports)}\"\nwait: (30s * 3)\nmerged: {...base.map; b: ($.name =~ \"^svc\")}"u8.ToArray(),
	evaluation).ConfigureAwait(false);
ArrayBufferWriter<byte> compact = new();
LodeNode data = evaluated.Document ?? throw new InvalidOperationException("The document was not evaluated.");
output.AppendLine($"evaluated: {new CompactWriter(compact, sorted: false).TryWrite(data, out _)} {Encoding.UTF8.GetString(compact.WrittenSpan)}");
LodeReadResult cycle = await LodeEvaluator.EvaluateAsync("a: (b)\nb: (a)"u8.ToArray()).ConfigureAwait(false);
foreach (LodeDiagnostic diagnostic in cycle.Diagnostics)
{
	output.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Code} {diagnostic.Line}:{diagnostic.Column} {diagnostic.Message}"));
}

// A schema with a default, a pattern, a union and a rule; a document that passes and one that does not.
LodeSchemaLoadResult loaded = await LodeSchema.LoadAsync(
	"type Port: int & 1..65535\ntype Service: {\n  name: string & =~\"^[a-z-]+$\" & len(1..32)\n  port: Port = 8080\n  mode: \"fast\" | \"safe\" = \"safe\"\n  replicas: int = 1\n}\nwhere (replicas < 10 || mode == \"safe\")"u8.ToArray(),
	new LodeSchemaOptions { TypeName = "Service" }).ConfigureAwait(false);
LodeSchema schema = loaded.Schema ?? throw new InvalidOperationException("The schema was not loaded.");
foreach (string sample in new[] { "name: \"api\"", "name: \"API\"; port: 70000; extra: 1", "name: \"api\"; mode: \"fast\"; replicas: 12" })
{
	LodeReadResult validated = await schema.ValidateAsync(Encoding.UTF8.GetBytes(sample)).ConfigureAwait(false);
	ArrayBufferWriter<byte> value = new();
	bool passed = validated.Document is { } valid && new CompactWriter(value, sorted: false).TryWrite(valid, out _);
	output.AppendLine($"validated: {passed} {Encoding.UTF8.GetString(value.WrittenSpan)}".TrimEnd());
	foreach (LodeDiagnostic diagnostic in validated.Diagnostics)
	{
		output.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Code} {diagnostic.Line}:{diagnostic.Column} {diagnostic.Path ?? "-"} {diagnostic.Message}"));
	}
}

// A document that names its schema, and the two resolvers with nothing allowed, which read and ask nothing.
LodeReadResult named = await LodeSchema.ValidateReferencedAsync(
	"%schema \"s.lode#T\"\na: 1"u8.ToArray(),
	new LodeSchemaOptions { SchemaResolver = new FileSchemaResolver([]) }).ConfigureAwait(false);
output.AppendLine($"file resolver: {named.Diagnostics[0].Code}");
using (HttpSchemaResolver http = new(new HttpSchemaResolverOptions()))
{
	LodeSchemaResolveResult asked = await http.ResolveAsync("https://schemas.example.com/s.lode", null, 1024).ConfigureAwait(false);
	output.AppendLine($"http resolver: {asked.Status}");
}

string printed = output.ToString().ReplaceLineEndings("\n");
Console.Write(printed);

// The embedded file may have either line ending.
using Stream resource = typeof(Drawing).Assembly.GetManifestResourceStream("expected-output.txt") ?? throw new InvalidOperationException("The expected lines are not embedded.");
using StreamReader expected = new(resource);
string wanted = (await expected.ReadToEndAsync().ConfigureAwait(false)).ReplaceLineEndings("\n");
if (printed != wanted)
{
	await Console.Error.WriteLineAsync("The output differs from expected-output.txt.").ConfigureAwait(false);
	return 1;
}

return 0;
